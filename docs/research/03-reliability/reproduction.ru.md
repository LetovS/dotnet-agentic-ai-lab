# Исследование 03 — Руководство по воспроизведению

[English version](reproduction.md) · [Исследование](README.ru.md) · [Исходные доказательства](evidence/manifest.json)

**Roadmap:** 01.6 — Reliability  
**Назначение:** воспроизведение Fault Injection Experiments (01.6.9) финальной версией harness.

## 1. Требования и границы

Цель — воспроизвести наблюдаемые контракты, а не точные исторические значения Latency, временные отметки, traceId и хеши. В исходном исследовании сохранены 14 отчётов и 49 успешных измерений. PASS негативного эксперимента означает правильную обработку отказа, а не обязательно HTTP 200.

Используйте ревизию репозитория, содержащую завершённый инструментарий 01.6.9. Историческая ревизия приложения `ca2e53165a8c9a5901d7ab3d5abfac632cc7f71f` предшествует коммиту harness; переключение на неё не даст финальных экспериментальных скриптов.

- Windows, PowerShell 7.4+, Git и `curl.exe` (историческая версия PowerShell — 7.6.11).
- Поддержка runtime/targeting .NET 9 и совместимый SDK. Ориентируйтесь на `global.json` и `.github/workflows/ci.yml`. Приведённые команды нативного Microsoft.Testing.Platform используют SDK .NET 10; приложение и Fault Server нацелены на .NET 9.
- Ollama с установленной `qwen2.5:3b` (исторический runtime 0.40.3, Model ID `357c53fb659c`). Если модели нет, выполните `ollama pull qwen2.5:3b`.
- Локальные порты 5006, 11434, 11435; отсутствие посторонних запросов во время экспериментов.

Исходное оборудование: Ryzen 5 5600, 32 GB RAM, CPU inference, контекст 4096. Зафиксируйте отличия окружения. Используйте изолированный локальный экземпляр: остановка Ollama и выгрузка модели мешают другим клиентам. Не выполняйте эксперименты против общих или production-сервисов. `Production` ниже — название окружения ASP.NET Core для локального тестирования.

Все команды выполняются в PowerShell 7 из корня репозитория. Запустите Ollama с локальной конфигурацией, обеспечив доступность порта 11434 на loopback. Перед запуском нового экземпляра убедитесь, что другого слушателя нет.

```powershell
$PSVersionTable.PSVersion
dotnet --info
git rev-parse HEAD
git status --short
ollama --version
ollama list
ollama ps
curl.exe --version
Test-NetConnection 127.0.0.1 -Port 11434
```

## 2. Сборка и автоматический регресс

Перед сборкой остановите уже работающие экспериментальные экземпляры приложения.

```powershell
dotnet restore AgenticAI.sln
if ($LASTEXITCODE -ne 0) { throw 'Restore failed.' }
dotnet build AgenticAI.sln --configuration Release --no-restore
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
dotnet test --solution AgenticAI.sln --configuration Release --no-build --no-restore
if ($LASTEXITCODE -ne 0) { throw 'Regression failed.' }
```

Историческая контрольная точка: 345 успешных тестов. Более поздние ревизии могут содержать дополнительные тесты. Для воспроизведения трёх повторных запусков Reliability Regression:

```powershell
1..3 | ForEach-Object {
    dotnet test --solution AgenticAI.sln --configuration Release --no-build --no-restore `
        --filter-class 'AgenticAI.Api.Tests.Integration.ReliabilityApiRegressionTests'
    if ($LASTEXITCODE -ne 0) { throw 'Reliability regression failed.' }
}
```

Исторически класс содержал 28 сценариев за запуск (84 выполнения за три запуска). Ожидаемые негативные тесты могут создавать записи `fail:` даже при PASS; ориентируйтесь на результат тестового раннера и код завершения. RED/GREEN-регресс зависимости OllamaSharp 5.5.0 → 5.5.3 описан в исследовании. Эта инструкция использует закреплённые версии зависимостей без их понижения.

## 3. Подготовка терминалов

Три отдельных терминала из корня репозитория: №1 — API, №2 — измерения, №3 — Fault Server.

### Терминал №1 — запуск API

Объявите функцию один раз. Каждый вызов работает в foreground. Перед новой конфигурацией останавливайте предыдущий API через Ctrl+C, кроме случаев, где явно требуется сохранить тот же процесс.

```powershell
function Start-LabApi {
    param(
        [string]$ProviderEndpoint = 'http://127.0.0.1:11434',
        [string]$Model = 'qwen2.5:3b',
        [int]$RequestTimeout = 180,
        [int]$ConnectTimeout = 5,
        [int]$MaxRetries = 1
    )

    $env:ASPNETCORE_ENVIRONMENT = 'Production'
    $env:DOTNET_ENVIRONMENT = 'Production'
    $env:AI__Ollama__Endpoint = $ProviderEndpoint
    $env:AI__Ollama__Model = $Model
    $env:AI__Ollama__ContextLength = '4096'
    $env:AI__Reliability__RequestTimeoutSeconds = [string]$RequestTimeout
    $env:AI__Reliability__ConnectTimeoutSeconds = [string]$ConnectTimeout
    $env:AI__Reliability__MaxRetries = [string]$MaxRetries
    $env:AI__Reliability__RetryDelayMilliseconds = '250'

    dotnet run --project src/AgenticAI.Api --configuration Release `
        --no-launch-profile -- --urls http://127.0.0.1:5006
}
```

Параметры harness (`-MaxRetries`, `-RequestTimeoutSeconds`, `-Model`, `-ProviderEndpoint`) описывают ожидаемую конфигурацию, а не перенастраивают работающий API. Функция задаёт фактические настройки приложения. Не допускайте расхождений.

### Терминал №2 — каталог результатов

```powershell
$runDir = Join-Path $env:TEMP ('agentic-ai-reliability-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $runDir -ErrorAction Stop | Out-Null
Write-Host "New reports: $runDir"
```

Не закрывайте этот терминал до окончания серии. Все 14 новых отчётов сохраняются здесь, а не в `docs/research/03-reliability/evidence`. После каждого запуска API проверяйте готовность перед запросами:

```powershell
Test-NetConnection 127.0.0.1 -Port 5006
Get-NetTCPConnection -LocalPort 5006 -State Listen |
    Select-Object LocalAddress, LocalPort, OwningProcess
```

### Терминал №3 — управляемый HTTP-сервер

Запустите до EXP-04. Во время экспериментов с реальной Ollama Fault Server можно не останавливать: используются разные порты.

```powershell
dotnet run --project tests/experiments/OllamaFaultServer --configuration Release `
    --no-launch-profile -- --urls http://127.0.0.1:11435
```

Проверка из терминала №2:

```powershell
Test-NetConnection 127.0.0.1 -Port 11435
Invoke-RestMethod -Uri 'http://127.0.0.1:11435/__fault/stats'
```

Сервер поддерживает `/__fault/reset` и `/__fault/stats`. Это последовательный исследовательский инструмент, а не аутентифицированный многопользовательский production-сервис Fault Injection. Привязывайте его только к loopback.

## 4. Baseline, отказ провайдера и Recovery (отчёты 01–03)

Запустите реальную Ollama. В терминале №1 выполните `Start-LabApi` с параметрами по умолчанию. Терминал №2:

```powershell
ollama ps
.\tests\experiments\Measure-ChatReliability.ps1 -Scenario baseline `
    -ReportPath (Join-Path $runDir '01-baseline.json')
$apiPidBefore = @(Get-NetTCPConnection -LocalPort 5006 -State Listen |
    Select-Object -ExpandProperty OwningProcess -Unique)
ollama ps
```

Ожидается: четыре HTTP 200, непустой текст и `completed` в обоих потоках. Зафиксируйте, была ли модель загружена; первый запрос может быть дольше из-за инициализации и загрузки модели.

**EXP-01:** остановите только Ollama (Quit из системного трея либо Ctrl+C в отдельном терминале `ollama serve`). API не перезапускайте. Убедитесь, что TCP 11434 недоступен, а TCP 5006 доступен. Затем в терминале №2:

```powershell
Test-NetConnection 127.0.0.1 -Port 11434
Test-NetConnection 127.0.0.1 -Port 5006
.\tests\experiments\Measure-ChatReliability.ps1 -Scenario provider-unavailable `
    -ReportPath (Join-Path $runDir '02-provider-unavailable.json')
```

Ожидается: четыре HTTP 503 ProblemDetails с `provider_unavailable`. Harness для реального провайдера не считает транспортные попытки.

**EXP-09 (Recovery после отказа):** запустите Ollama с прежними настройками, сохранив работающий API. Терминал №2:

```powershell
Test-NetConnection 127.0.0.1 -Port 11434
$apiPidAfter = @(Get-NetTCPConnection -LocalPort 5006 -State Listen |
    Select-Object -ExpandProperty OwningProcess -Unique)
if ($apiPidBefore.Count -ne 1 -or $apiPidAfter.Count -ne 1 -or
    $apiPidBefore[0] -ne $apiPidAfter[0]) { throw 'API process changed.' }
.\tests\experiments\Measure-ChatReliability.ps1 -Scenario recovery `
    -ReportPath (Join-Path $runDir '03-recovery-outage.json')
```

Ожидается: четыре HTTP 200 при том же PID приложения. Наблюдения доступности портов и PID сохраняйте отдельно от JSON-отчётов.

## 5. Отсутствующая модель и Timeout до delta (отчёты 04–05)

**EXP-02:** оставьте Ollama работающей, остановите API и запустите в терминале №1:

```powershell
Start-LabApi -Model 'reliability-missing-model:latest'
```

Проверьте оба слушателя и отсутствие модели; не скачивайте её. Терминал №2:

```powershell
ollama list
.\tests\experiments\Measure-ChatReliability.ps1 -Scenario model-unavailable `
    -Model 'reliability-missing-model:latest' `
    -ReportPath (Join-Path $runDir '04-model-unavailable.json')
```

Ожидается: четыре HTTP 503 с `model_unavailable`.

**EXP-03:** остановите API и запустите с исходной моделью и Deadline одну секунду в терминале №1:

```powershell
Start-LabApi -RequestTimeout 1 -ConnectTimeout 1
```

Терминал №2:

```powershell
.\tests\experiments\Measure-ChatReliability.ps1 -Scenario timeout-before-first-delta `
    -RequestTimeoutSeconds 1 `
    -ReportPath (Join-Path $runDir '05-timeout-before-first-delta.json')
```

Harness выгружает модель и проверяет `/api/ps` перед каждым запросом, за пределами измеряемого интервала. Ожидается: четыре HTTP 504 ProblemDetails с `provider_timeout`.

Этот тест на реальной модели зависит от времени. На более быстром оборудовании Streaming может начаться до Deadline (HTTP 200, затем SSE `error`) либо запрос успеет завершиться. Сохраните фактический отчёт и отделите такое поведение от ожидаемого Timeout до delta. Не исправляйте доказательства ради PASS. Детерминированная проверка зависшего чтения обеспечивается контролируемыми регрессионными тестами. Клиентское время чуть больше секунды само по себе не доказывает дефект кооперативного Deadline.

## 6. Контролируемые Timeout и Cancellation (отчёты 06–07)

Убедитесь, что финальный Fault Server работает. **EXP-04:** остановите API и запустите в терминале №1:

```powershell
Start-LabApi -ProviderEndpoint 'http://127.0.0.1:11435' `
    -RequestTimeout 3 -ConnectTimeout 1
```

Терминал №2:

```powershell
.\tests\experiments\Measure-ChatReliability.ps1 -Scenario timeout-after-first-delta `
    -RequestTimeoutSeconds 3 -MaxRetries 1 `
    -ReportPath (Join-Path $runDir '06-timeout-after-first-delta.json')
```

Ожидается: оба Streaming endpoints возвращают HTTP 200, строго `delta` → `error` с `provider_timeout`, по одному обращению к провайдеру и без `completed`. Сервер передаёт `Partial response` и приостанавливает ответ на 10 с. Проверьте два сообщения об отмене в консоли Fault Server (по одному на запрос).

**EXP-05a:** остановите API и запустите с Deadline 180 с в терминале №1:

```powershell
Start-LabApi -ProviderEndpoint 'http://127.0.0.1:11435' `
    -RequestTimeout 180 -ConnectTimeout 1
```

Явно сбросьте режим Fault Server: самостоятельный Cancellation harness не выбирает и не сбрасывает режим автоматически. Терминал №2:

```powershell
Invoke-RestMethod -Uri 'http://127.0.0.1:11435/__fault/reset' `
    -Method Post -ContentType 'application/json' `
    -Body (@{ mode = 'timeout-after-first-delta' } | ConvertTo-Json -Compress)
.\tests\experiments\Measure-ChatCancellation.ps1 `
    -ReportPath (Join-Path $runDir '07-client-cancellation.json')
Invoke-RestMethod -Uri 'http://127.0.0.1:11435/__fault/stats'
```

Ожидается: четыре успешных наблюдения отмены (`callerCancelled=true`, `guardCancelled=false`, `cancellationObserved=true`). Buffered отменяется при ожидании заголовков через 1000 мс; Streaming получает HTTP 200 и `Partial response`, затем отменяется через 250 мс. Проверьте четыре новых сообщения об отмене в логе Fault Server и четыре обращения в текущем запуске. API не должен классифицировать отмену клиента как `provider_timeout`. Глубинный `SocketException` совместим с отменой, если harness обнаружил `OperationCanceledException` в цепочке и сработал Caller Token.

Логи сервера — отдельное доказательство достижения отменой удалённой HTTP-зависимости. Они не доказывают остановку inference внутри реальной Ollama.

## 7. Cancellation на реальной Ollama и Recovery (отчёты 08–10)

Остановите API и запустите `Start-LabApi` с параметрами по умолчанию в терминале №1. Прогрев в терминале №2:

```powershell
.\tests\experiments\Measure-ChatReliability.ps1 -Scenario baseline `
    -ReportPath (Join-Path $runDir '08-baseline-warmup.json')
ollama ps
```

Ожидается: четыре HTTP 200 и контекст модели 4096. При воспроизведении исходной конфигурации проверьте CPU-режим.

**EXP-05b:** выполните следующий блок целиком в терминале №2 (либо сохраните как временный `.ps1`). Исходный запрос и SSE-ответ записываются в отдельный подкаталог. Deadline curl — три секунды, Deadline API остаётся 180 с.

```powershell
& {
    $ErrorActionPreference = 'Stop'
    $PSNativeCommandUseErrorActionPreference = $false
    $rawDir = Join-Path $runDir 'curl'
    New-Item -ItemType Directory -Path $rawDir -Force | Out-Null
    $requestPath = Join-Path $rawDir 'request.json'
    $responsePath = Join-Path $rawDir 'response.sse'
    $reportPath = Join-Path $runDir '09-client-cancellation-real.json'
    if ((Test-Path $requestPath) -or (Test-Path $responsePath) -or (Test-Path $reportPath)) {
        throw 'Use a fresh output directory for a new cancellation run.'
    }
    $payload = @{
        message = 'List integers from 1 to 200, one per line. Do not stop early.'
        options = @{ temperature = 0; topP = 0.9; maxOutputTokens = 256; seed = 42 }
    }
    $payload | ConvertTo-Json -Depth 10 |
        Set-Content -LiteralPath $requestPath -Encoding utf8NoBOM
    $watch = [System.Diagnostics.Stopwatch]::StartNew()
    $httpStatus = curl.exe --silent --show-error --no-buffer --max-time 3 `
        --request POST --header 'Content-Type: application/json' `
        --header 'Accept: text/event-stream' --data-binary "@$requestPath" `
        --output "$responsePath" --write-out '%{http_code}' `
        'http://127.0.0.1:5006/api/chat/stream'
    $curlExitCode = $LASTEXITCODE
    $watch.Stop()
    $body = if (Test-Path -LiteralPath $responsePath) {
        [string](Get-Content -LiteralPath $responsePath -Raw)
    } else {
        ''
    }
    $deltaCount = [regex]::Matches($body, '(?m)^event: delta\r?\ndata: [^\r\n]+\r?\n\r?\n').Count
    $hasTerminal = $body -match '(?m)^event: (completed|error)\r?$'
    $status = [int]$httpStatus
    $passed = $curlExitCode -eq 28 -and $status -eq 200 -and
        $deltaCount -gt 0 -and -not $hasTerminal
    $report = [ordered]@{
        scenario = 'client-cancellation-real-ollama'
        providerKind = 'real-ollama'
        model = 'qwen2.5:3b'
        gitCommit = (git rev-parse HEAD)
        recordedAtUtc = [DateTimeOffset]::UtcNow.ToString('o')
        requestTimeoutSeconds = 180
        clientTimeoutSeconds = 3
        request = $payload
        statusCode = $status
        curlExitCode = $curlExitCode
        deltaCount = $deltaCount
        hasTerminalEvent = $hasTerminal
        totalMs = [Math]::Round($watch.Elapsed.TotalMilliseconds, 3)
        body = $body
        passed = $passed
    }
    $report | ConvertTo-Json -Depth 20 | Set-Content -LiteralPath $reportPath -Encoding utf8
    [pscustomobject]$report | Select-Object statusCode, curlExitCode, deltaCount, hasTerminalEvent, totalMs, passed
    Write-Host "Report: $reportPath"
}
```

Ожидается: curl exit code 28 (истёк клиентский Deadline), HTTP 200, хотя бы один полный delta и отсутствие терминального события. В историческом запуске получено 49 полных delta; это не критерий приёмки. Если генерация завершилась раньше отмены или delta не получен, сохраните результат как нерезультативный для данного сценария. Точное время остановки inference установить нельзя.

**EXP-09 (Recovery после Cancellation):** не перезапускайте ни API, ни Ollama. Терминал №2:

```powershell
.\tests\experiments\Measure-ChatReliability.ps1 -Scenario recovery `
    -ReportPath (Join-Path $runDir '10-recovery-cancellation.json')
```

Ожидается: четыре HTTP 200. Это подтверждает дальнейшую доступность сервиса, но не мгновенную остановку отменённого inference.

## 8. Некорректные ответы и Bounded Retry (отчёты 11–14)

Остановите API и запустите в терминале №1:

```powershell
Start-LabApi -ProviderEndpoint 'http://127.0.0.1:11435' -MaxRetries 2
```

Конфигурация: Deadline 180 с, Connect Timeout 5 с, задержка Retry 250 мс, две повторные попытки (три Buffered-вызова с учётом исходного). Между четырьмя следующими сценариями перезапуск не требуется. Финальный Reliability harness сбрасывает режим перед каждым endpoint, сверяет идентификатор запуска, число обращений и тела повторных запросов. Терминал №2:

```powershell
.\tests\experiments\Measure-ChatReliability.ps1 -Scenario invalid-response-before-delta `
    -MaxRetries 2 -ReportPath (Join-Path $runDir '11-invalid-before-delta.json')
.\tests\experiments\Measure-ChatReliability.ps1 -Scenario invalid-response-after-delta `
    -MaxRetries 2 -ReportPath (Join-Path $runDir '12-invalid-after-delta.json')
.\tests\experiments\Measure-ChatReliability.ps1 -Scenario retry-recovery `
    -MaxRetries 2 -ReportPath (Join-Path $runDir '13-retry-recovery.json')
.\tests\experiments\Measure-ChatReliability.ps1 -Scenario retry-exhaustion `
    -MaxRetries 2 -ReportPath (Join-Path $runDir '14-retry-exhaustion.json')
```

| Сценарий | Buffered (на endpoint) | Streaming (на endpoint) | API / запросы к провайдеру |
|---|---|---|---:|
| EXP-06a: Invalid до delta | 502, invalid_provider_response, 1 попытка | Аналогично | 4 / 4 |
| EXP-06b: Invalid после delta | Не измеряется | 200, delta → error, invalid_provider_response, 1 попытка | 2 / 2 |
| EXP-07: Retry Recovery | 200, Recovery response, 2 попытки | 503, provider_overloaded, 1 попытка | 4 / 6 |
| EXP-08: Retry Exhaustion | 503, provider_overloaded, 3 попытки | 503, provider_overloaded, 1 попытка | 4 / 8 |
| Итого | | | 14 / 20 |

Для всех четырёх Buffered-измерений с Retry требуется `sameRequestBody=true`. В публичных ответах не должно быть внедрённого маркера `FAULT_TEST_PRIVATE_DETAIL`. Количество обращений измеряется на стороне провайдера, а не выводится из Latency. Одинаковые тела запросов сами по себе не доказывают идемпотентность.

## 9. Целостность доказательств и итог серии

Проверьте исторический манифест без его изменения:

```powershell
$evidence = 'docs/research/03-reliability/evidence'
$manifest = Get-Content -LiteralPath (Join-Path $evidence 'manifest.json') -Raw | ConvertFrom-Json
foreach ($entry in $manifest.reports) {
    $path = Join-Path $evidence $entry.file
    $hash = (Get-FileHash -LiteralPath $path -Algorithm SHA256 -ErrorAction Stop).Hash
    if ($hash -ne $entry.sha256) { throw "Evidence hash mismatch: $($entry.file)" }
}
$manifest | Select-Object reportCount, measurementCount, passed, failed
```

Исторический итог: 14 отчётов, 49 измерений, 49 PASS, 0 FAIL. SHA256 сравнивает байты. Преобразование окончаний строк при checkout или повторная сериализация могут изменить хеши. Исследуйте расхождения, а не обновляйте манифест для их сокрытия.

Подсчитайте новые отчёты в `$runDir`. Curl-отчёт содержит одно измерение в корне JSON, остальные 13 — массивы `results`. Внешний `@(...)` нормализует оба формата. Используйте явное суммирование вместо перечисления свойств словаря.

```powershell
$files = @(Get-ChildItem -LiteralPath $runDir -File -Filter '*.json' | Sort-Object Name)
$summary = [pscustomobject]@{ reportCount = $files.Count; measurementCount = 0; passed = 0; failed = 0 }
$entries = @(foreach ($file in $files) {
    $report = Get-Content -LiteralPath $file.FullName -Raw | ConvertFrom-Json
    $measurements = @(if ($null -ne $report.PSObject.Properties['results']) {
        $report.results
    } else {
        $report
    })
    if ($measurements.Count -eq 0) { throw "Empty report: $($file.Name)" }
    $passedCount = 0
    foreach ($measurement in $measurements) {
        if ($measurement.passed -isnot [bool]) { throw "Invalid passed field: $($file.Name)" }
        if ($measurement.passed) { $passedCount++ }
    }
    $summary.measurementCount += $measurements.Count
    $summary.passed += $passedCount
    $summary.failed += $measurements.Count - $passedCount
    [pscustomobject]@{
        file = $file.Name
        measurements = $measurements.Count
        passed = $passedCount
        failed = $measurements.Count - $passedCount
    }
})
$entries | Format-Table -AutoSize
$summary | Format-List
if ($summary.reportCount -ne 14 -or $summary.measurementCount -ne 49 -or
    $summary.passed -ne 49 -or $summary.failed -ne 0) {
    throw 'Reproduction differs from the original 14/49/49/0 result. Inspect the new reports.'
}
```

Из 49 API-запросов 29 выполнены в окружении реальной Ollama (включая недоступность, отсутствие модели, повторные Baseline и Recovery), 20 — с управляемым HTTP-сервером. 20 обращений к провайдеру, измеренные в разделе 8, — отдельная величина, её нельзя прибавлять к числу API-запросов. Расхождения в сценариях, зависящих от времени, требуют исследования, а не искусственного PASS.

Остановите экспериментальные API и Fault Server через Ctrl+C. Закройте выделенные терминалы или восстановите прежние переменные окружения. Восстановите исходное состояние Ollama, если меняли его. Новые отчёты, консольные наблюдения и логи тестов храните отдельно от исходного evidence.

## 10. Границы приёмки

Успешное воспроизведение требует ожидаемых протокольных контрактов, наблюдений Cancellation, совпадения количества обращений, сохранности исходных доказательств и успешного регресса выбранной ревизии. Хеши новых отчётов, Latency и traceId не должны совпадать с историческими. Финальный harness содержит более строгие проверки: воспроизведение поведения не является побайтовым повторением всех ранних экспериментов.

Локальное воспроизведение не доказывает Production-grade Availability, точное время остановки inference, нагрузочную способность или универсальную безопасность Retry Policy. См. [ограничения исследования](README.ru.md#16-ограничения-и-технический-долг) и [универсальную шпаргалку](../../cheatsheets/reliability-cheatsheet.ru.md).
