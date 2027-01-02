# Application benchmark — методика, калибровка и harness (01.7.6)

Статус: калибровка 01.7.6.1–2, измерительный harness 01.7.6.3 и локальные Smoke/Pilot 01.7.6.4 приняты 2027-01-02. Issue #15. Основные измерения 01.7.7 предстоят.

## Вопрос исследования и границы

Сравнить публичные `/api/chat` и `/api/chat/stream` с нативным запросом Ollama, используя **фактический upstream payload, сформированный OllamaSharp**. Нельзя просто вычесть ранее измеренное время прямого вызова Ollama из времени ответа приложения: могут различаться эффективные параметры генерации, транспорт, состояние модели и объём вычислений.

Текущий API передаёт temperature, top-p, top-k, max output tokens и seed; context length задаётся при создании клиента. Native Harness дополнительно фиксирует GPU offload, penalties, thinking (где применимо) и keep-alive. Отсутствие параметра не означает равенство явно указанному native-значению. На этапе калибровки не меняем production-код, DTO, appsettings, зависимости и solution.

## Топология калибровки

```text
Application: client -> AgenticAI.Api :5006 -> relay :11436 -> Ollama :11434
Replay:      client -----------------------> relay :11436 -> Ollama :11434
```

Лабораторный relay принимает только loopback POST `/api/chat` для P01 (`qwen2.5:3b`), не является универсальным прокси. Добавляет `options.num_gpu = 0`, если значение отсутствует или null, отклоняет ненулевое значение, сохраняет остальные семантические поля и исходные байты обоих JSON. Повторная сериализация JSON может изменить пробелы и экранирование. Это явно контролируемый CPU-only эксперимент, а не нетронутый запрос production-приложения. Thinking, keep-alive и penalties не подменяются. Replay отправляет исходный захваченный запрос через тот же relay и должен получить идентичный SHA-256 эффективного запроса.

Выполняем один запрос за раз; relay не повторяет запросы, retries приложения на время калибровки отключаем. Relay передаёт upstream status, content type и байты тела, но не исходное HTTP wire framing и не все заголовки. Потоковые чтения сразу передаются дальше, однако запись evidence происходит до завершения обработчика. **Режим calibration-v1 не предназначен для измерения latency.** Для измерений ниже добавлен deferred-v1.

## Воспроизведение (Windows / PowerShell 7.4+)

Остановить ранее запущенный API и других потребителей Ollama. `ollama ps` должен быть пустым. Три терминала из корня репозитория. Для каждой калибровки запускать свежий relay.

Терминал 1 (режим калибровки):

```powershell
Remove-Item Env:Benchmark__DeferredCapture -ErrorAction SilentlyContinue
dotnet run --project tests/experiments/OllamaBenchmarkRelay/OllamaBenchmarkRelay.csproj --configuration Release --no-launch-profile
```

Терминал 2 (переменные окружения только для текущего процесса, без изменений репозитория):

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Production'
$env:DOTNET_ENVIRONMENT = 'Production'
$env:AI__Ollama__Endpoint = 'http://127.0.0.1:11436'
$env:AI__Ollama__Model = 'qwen2.5:3b'
$env:AI__Ollama__ContextLength = '4096'
$env:AI__Reliability__MaxRetries = '0'
$env:AI__Reliability__RequestTimeoutSeconds = '180'
dotnet run --project src/AgenticAI.Api/AgenticAI.Api.csproj --configuration Release --no-launch-profile -- --urls http://127.0.0.1:5006
```

Терминал 3:

```powershell
Invoke-RestMethod http://127.0.0.1:11436/__benchmark/health
Invoke-RestMethod http://127.0.0.1:5006/api/health
.\tests\experiments\Measure-ApplicationProbe.ps1 -ExpectedServerVersion '0.40.26'
```

Четыре cold-вызова: Buffered application, Buffered replay, Streaming application, Streaming replay. Cold означает пустую резидентность в Ollama, а не очищенный файловый кеш ОС. Используется тот же синтетический Q01, что и в Native Harness. После каждого запроса проверяется runtime, затем выгружается только P01. Не пользоваться Swagger, другими клиентами и desktop inference во время калибровки.

Приёмка: `passed=True`, `completedModes=2`, нет run/cleanup errors; один upstream-вызов на запрос; зафиксированные версия и digest; CPU-only, context 4096, ожидаемый runner; проверены фактически переданные options и user message; хеши исходного и эффективного запроса совпадают внутри каждой replay-пары; валидное завершение upstream и публичный JSON/SSE; публичный текст точно совпадает с собственным upstream content. Равенство текста двух независимых inference-запросов наблюдается, но не является обязательным условием калибровки. Фактический upstream `stream` и media type сохраняются; нельзя определять их только по публичному endpoint. Если stream отсутствует/null, в измерительном варианте опираемся на наблюдаемый content type.

Сохранить весь каталог калибровки (отчёт и четыре sample-каталога), путь выводится скриптом. При ошибке до копирования capture сохранить также исходный каталог relay из терминала 1. Передать отчёт и захваченные запросы/ответы; не использовать приватные prompts или credentials. После калибровки остановить оба процесса; закрыть терминал конфигурации либо удалить временные переменные окружения. `ollama ps` должен быть пустым.

## Проектные требования к парному harness (01.7.6.3–4)

- P01 и Q01–Q05; фиксированные параметры API и сохранённый эффективный native request. Buffered JSON и SSE — отдельные группы. Если provider streaming mode отличается от публичного, сохранять этот факт, не менять режим неявно.
- Для каждой задачи/режима один capture; проверять идентичность эффективных байтов во всех измерениях. Native replay через тот же relay с явно фиксированным CPU-only. Отдельно прогревать приложение; перед каждым измерением прогревать соответствующий путь тем же запросом. Чередовать порядок Application/Replay. Проверять version, digest, residency, context, кешированные входные токены, число выходных токенов и содержание ответа.
- Измерять headers, первый непустой текстовый фрагмент и первый непробельный текст для streaming, terminal/EOF total; сохранять исходные байты, декодированный текст и native terminal metrics. Для buffered TTFC недоступен. Число chunks не равно числу токенов. Native durations и клиентский монотонный таймер имеют разную область измерения.
- Разделять валидность протокола и сопоставимость пары. Сохранять несовпадения текста, количества токенов и кеша; не считать такие пары чистой оценкой overhead и не повторять запросы ради нужного результата.
- Разницу клиентских задержек и остаток между клиентским и native time описывать как наблюдаемые оценки, а не точное CPU-время .NET: они включают транспорт и инструментализацию, а provider time варьируется. Позднее можно добавить controlled provider для изоляции затрат приложения.
- Не объединять relay-based выборку с предыдущим direct-native baseline. P02/P03 отложить до явного контроля и проверки thinking policy.

Native Benchmark оставляем неизменным. Калибровка не является измерительной серией.

## Фактическая калибровка (02.01.2027)

Источник: `application-calibration-evidence.zip`, запуск `application-probe-20270102-192553-9769578e`. Отчёт совпадает с отдельно переданным файлом побайтно. Независимо проверены SHA-256 всех 20 файлов сущностей запросов/ответов, четыре пары runtime snapshots и декодированные ответы. Git `f990e18925ff8380d2d0e17a9e4988990b40aa80` (dirty: исходники калибровки ещё не были закоммичены), Ollama 0.40.26. Исторический SHA-256 relay: `D3BEA47F301A9F5806AF9D8713609C1BDCA82FD5FFDE2F21B5E99059D74BBCEA`; probe: `1F5E8050B30FE2B858202C13F872C1D89D36460BC6F682F59C16DE07E2F32C4B`. Архив калибровки храним отдельно от измерительной серии.

Наблюдаемый upstream contract: модель P01, одно сообщение user, options `num_ctx=4096`, `temperature=0`, `seed=42`, `num_predict=256`, `top_k=40`, `top_p=0.9`; явный `stream=false/true`; `CustomHeaders={}`. Полей penalties, keep-alive и thinking нет. Relay добавляет только `num_gpu=0`. В обоих режимах HTTP 200, корректный terminal, 52 входных токена, 0 кешированных, 38 выходных. Все четыре текста одинаковы; это не доказывает правильность ответов. Before snapshots пусты, after snapshots: P01, VRAM 0, context 4096, runtime runner `llamacpp`. Buffered application upstream потратил 3930,609 мс на загрузку модели, replay — 1820,455 мс; разница не является накладными расходами приложения.

## Реализация 01.7.6.3 — отложенный захват и измерительный Replay

`OllamaBenchmarkRelay/Program.cs` поддерживает `Benchmark__DeferredCapture=true`. По умолчанию сохраняется совместимый с `Measure-ApplicationProbe.ps1` режим калибровки. Health возвращает `captureMode` и `pendingCaptureIndex`. В deferred-v1 relay хранит один sample в памяти и отдаёт upstream body без записи файлов sample. Следующий inference запрещён до явного `POST /__benchmark/persist/{index}`. Команда сохранения отправляется строго после остановки клиентского таймера. Размеры захвата ограничены существующими лимитами. Не останавливать relay с pending evidence. При ошибке сохранять и каталог relay, и клиентский отчёт; при аварийном завершении процесса несохранённый захват может быть потерян.

`Measure-ApplicationBenchmark.ps1` повторяет фактически захваченный запрос Discovery. Проверяются точный контракт калибровки, совпадение исходных и эффективных SHA-256 на каждом последующем вызове, один capture на запрос, корректные public/native terminal protocol, точное совпадение клиентского и собственного upstream текста, резидентность P01, VRAM 0/context 4096 и версия runtime. Production-код не изменён.

Для каждой группы mode/task выполняется один Application Discovery для прогрева endpoint и захвата payload. Порядок пар A/R и R/A чередуется по всей серии; каждый путь получает собственный идентичный Warmup непосредственно перед Measurement (проверки evidence и runtime snapshots вне измеряемого интервала). Первый Discovery стартует с выгруженной модели, остальные требуют резидентности. Общий pooled client и relay; нет конкурентных запросов, harness не делает автоматические retry. Retry приложения отключается конфигурацией запуска. Равенство кеша проверяется по native metrics, а не предполагается.

Клиент сохраняет монотонные timestamps получения headers и завершения каждого чтения в памяти, останавливает таймер по EOF. Затем сохраняет, хеширует и разбирает данные. В Streaming timestamp полного SSE event / NDJSON record определяется чтением, доставившим завершающий разделитель; последний NDJSON без LF наблюдается при EOF. Смещения в UTF-8 байтах, а не символах. Несколько кадров одного чтения могут иметь одинаковый timestamp. `firstContentMs` — первый непустой текстовый фрагмент, `firstNonWhitespaceContentMs` — первый непробельный. Buffered TTFC и время terminal event недоступны (`null`). Chunks/events не равны токенам. Измерение включает клиент, транспорт, планировщик, буферизацию relay в памяти и сериализацию приложения. Это не нетронутый direct-native benchmark.

На sample сохраняются client request/response, read checkpoints, streaming frames, runtime before/after, upstream request/effective request/response и manifest, decoded text и measurement. `results` содержит Discovery/Warmup/Measurement; `pairs` ссылается на два измерения и два прогрева. Сопоставимость пары требует идентичного effective request, равенства prompt count, равного положительного cached count, равенства generated count и текста, совпадения текста каждого прогрева с соответствующим измерением, нормального stop в обоих измерениях и прогревах. Несопоставимые пары не удаляем и не повторяем автоматически. Валидный ответ с текстом при `length` сохраняем, но не включаем в сопоставимые пары; отсутствие финального текста, нарушение протокола, неожиданный запрос или drift окружения останавливают серию с частичным evidence.

A — Application, R — Replay. `clientDeltaMs = clientA - clientR`, `nativeDeltaMs = nativeA - nativeR`, `residualDeltaMs = (clientA-nativeA) - (clientR-nativeR)`; для streaming также `ttfcDeltaMs`. Отрицательные значения сохраняем. Результаты группируем по режимам и задачам, не называем точным CPU time .NET: области измерения часов различны, потоковая обработка перекрывается, provider latency варьируется. Сопоставимость не гарантирует причинную изоляцию. Нужны повторные парные измерения и оценка разброса; единичная пара не даёт устойчивой оценки overhead. Семантическое качество проверяем отдельно.

## Smoke/Pilot 01.7.6.4 и Measurement 01.7.7

Остановить старые relay и API. Release, три терминала PowerShell 7 в корне репозитория, никаких других клиентов Ollama, пустой `ollama ps`. Для **каждой** серии свежий relay. Перезапускать и API между Smoke/Pilot/Measurement для одинаковой процедуры прогрева процесса. До запуска выполнить сборку. В обоих процессах задаём Warning logging, чтобы не писать подробные request logs в измеряемом интервале (заданное условие запуска, harness его непосредственно не проверяет).

```powershell
# Терминал 1
$env:Benchmark__DeferredCapture = 'true'
$env:Logging__LogLevel__Default = 'Warning'
${env:Logging__LogLevel__Microsoft.AspNetCore} = 'Warning'
dotnet run --project tests/experiments/OllamaBenchmarkRelay/OllamaBenchmarkRelay.csproj --configuration Release --no-launch-profile
```

```powershell
# Терминал 2
$env:ASPNETCORE_ENVIRONMENT = 'Production'
$env:DOTNET_ENVIRONMENT = 'Production'
$env:Logging__LogLevel__Default = 'Warning'
${env:Logging__LogLevel__Microsoft.AspNetCore} = 'Warning'
$env:AI__Ollama__Endpoint = 'http://127.0.0.1:11436'
$env:AI__Ollama__Model = 'qwen2.5:3b'
$env:AI__Ollama__ContextLength = '4096'
$env:AI__Reliability__MaxRetries = '0'
$env:AI__Reliability__RequestTimeoutSeconds = '180'
dotnet run --project src/AgenticAI.Api/AgenticAI.Api.csproj --configuration Release --no-launch-profile -- --urls http://127.0.0.1:5006
```

```powershell
# Терминал 3, сначала Smoke
Invoke-RestMethod http://127.0.0.1:11436/__benchmark/health
Invoke-RestMethod http://127.0.0.1:5006/api/health
ollama ps
.\tests\experiments\Measure-ApplicationBenchmark.ps1 -ExpectedServerVersion '0.40.26' -Phase Smoke -Modes Buffered,Streaming -PromptCount 1 -PairsPerPrompt 1
```

Health: `deferred-v1`, count 0, inactive, pending отсутствует. Smoke: 2 Discovery, 4 Warmup, 4 Measurement, 2 пары, всего 10 валидных запросов. До Pilot проверить отчёт и raw evidence. Перезапустить оба процесса с той же конфигурацией, затем:

```powershell
.\tests\experiments\Measure-ApplicationBenchmark.ps1 -ExpectedServerVersion '0.40.26' -Phase Pilot -Modes Buffered,Streaming -PromptCount 2 -PairsPerPrompt 2
```

Pilot: 4 Discovery, 16 Warmup, 16 Measurement, 8 пар, всего 36 валидных запросов. Для каждой группы mode/task порядок A/R и R/A. Приёмка: числа запросов и пар, все проверки request/protocol/environment, нет run/cleanup errors, нет pending capture, пустой `ollama ps`. Разобрать несопоставимые пары; не повторять ради устранения разброса. Сохранить отчёты и samples. После локальной приёмки закоммитить harness и документацию. `Measurement` требует чистый Git и повторно проверяет commit/status/source hashes в конце. Основная матрица 01.7.7 после Pilot — пять задач, оба режима, четыре пары на группу: 40 пар, 80 Measurement, 80 Warmup и 10 Discovery (170 запросов). Локальная сборка Release, Smoke и Pilot успешно выполнены. В среде подготовки нет .NET/PowerShell runtime; свидетельства выполнения получены с локального Windows-хоста.

## Локальная приёмка (2027-01-02)

| Серия | Запросы | Измерения | Сопоставимые пары | Run / cleanup errors |
|---|---:|---:|---:|---:|
| Smoke | 10/10 | 4/4 | 2/2 | 0 |
| Pilot | 36/36 | 16/16 | 8/8 | 0 |

Обе серии: Ollama 0.40.26, P01, context 4096, CPU-only, `deferred-v1`, `WarmRepeated`, Git `f990e18925ff8380d2d0e17a9e4988990b40aa80`, `gitDirty=true` (harness ещё не закоммичен). SHA-256 скрипта: `42D7C1436319C26743F961D81231F1825B798ED9FFA2C58A3B0C9FDE63711C5C`. SHA-256 исходника relay: `B9D8FDFF5AC447C986EE767080E5D30570676830126B5CE172935E9156314618`. SHA-256 отчёта Pilot: `d47f5f6a3b4bc81535e95b5b5ec4d0755f695a06d4f49cd1af6eb5e0166a9595`.

Evidence Pilot: `application-benchmark-20270102-195314-df5cb489.rar` (415 файлов). Независимо проверены 180/180 хешей request/response entities, соответствие всех 36 measurement records отчёту, форма original/effective request, runtime snapshots, идентичность публичного текста upstream, 210 клиентских SSE events и 168 клиентских NDJSON records, время получения кадров по read checkpoints, ссылки на записи восьми пар и арифметика задержек. Все измерения Q01: 52 prompt tokens, 51 cached, 38 generated; Q02: 45, 44 и 4 соответственно. Q02 вернул `391`; текст Q01 совпал между путями, но объяснение HTTP 502 не раскрывает явно семантику gateway/upstream. Совпадение текста не означает прохождение оценки качества.

Residual delta Pilot (мс; две пары на задачу и режим):

| Режим | Q01 mean | Q02 mean | Overall mean | Median | Min | Max |
|---|---:|---:|---:|---:|---:|---:|
| Buffered | 2.76945 | 1.13805 | 1.95375 | 1.86550 | 0.85120 | 3.23280 |
| Streaming | 1.16795 | -0.04340 | 0.56228 | 0.82180 | -0.82900 | 1.43450 |

Это диагностические результаты Pilot, не основная выборка. Отрицательные residual delta сохраняем. Разность остатков времени не является изолированным временем выполнения .NET. Warning logging и Release — заданные условия запуска; хеши исходников сами по себе не подтверждают точное содержимое запущенного бинарника. Проблема со старой сборкой Relay устранена очисткой и пересборкой; до измерений health должен показывать `captureMode=deferred-v1`. Для имени переменной окружения PowerShell с точкой необходим синтаксис `${env:...}`, исправленный выше. После Pilot изменения runtime-кода не требуются.

## Основная серия (01.7.7)

Сначала закоммитить принятые скрипты, проект relay и актуализированную документацию. Проверить чистый working tree. Остановить оба процесса и запустить свежие Release-процессы с теми же переменными окружения, как выше. Проверить Relay count 0, inactive, pending null, deferred-v1, health API и пустой `ollama ps`. В PowerShell 7:

```powershell
.\tests\experiments\Measure-ApplicationBenchmark.ps1 -ExpectedServerVersion '0.40.26' -Phase Measurement -Modes Buffered,Streaming -PromptCount 5 -PairsPerPrompt 4
```

Ожидаем 170 валидных запросов (10 Discovery, 80 Warmup, 80 Measurement), 40 завершённых пар, отсутствие run/cleanup errors. Честно фиксируем число comparable/non-comparable; 40 сопоставимых пар желательно, но не повод отбрасывать или повторять валидные несовпадения. Сохраняем все raw evidence и отчёты. Smoke/Pilot не включаем в основную статистику. Анализ по режимам и задачам; режимы измеряются отдельными блоками, в каждой группе две пары A/R и две R/A. Из этой методики не следуют выводы о конкурентной нагрузке, других моделях, прямом native без relay или производительности conversation endpoints.
