# Методология и воспроизведение

[English version](methodology.md) · [Исследование](README.ru.md) · [Данные](results/README.md)

## Протокол

1. Запустить Ollama, проверить модель и загруженный контекст (`ollama --version`, `ollama show qwen2.5:3b`, `ollama ps`). Зафиксировать tag, ID/digest, квантизацию, версию runtime, CPU/GPU, контекст, параллелизм и keep-alive. Сохранить вывод команд для следующего воспроизводимого снимка.
2. Запустить API с локальным endpoint в `AI:Ollama`, `Model=qwen2.5:3b`, `ContextLength=4096`. Для изменения зарегистрированной singleton-модели/конфигурации перезапустить API. Переменная `MODEL` в k6 маркирует отчёт, а не выбирает серверную модель.
3. Запускать k6 с одним VU, shared iterations и тем же prompt в setup/warmup, что и в измеряемом сценарии. Использовать `tests/k6/generation-options.js`. В каждой матрице меняется один sampling-параметр, остальные остаются baseline. Seed проверяется при фиксированных настройках, бюджет выхода — на техническом prompt.
4. Сохранять JSON-строки консоли вне репозитория до проверки. Фиксировать Git HEAD, dirty status, хеш сценария, конфигурацию и runtime. Историческая метка `a36f78d` не идентифицирует незакоммиченные правки JS и конфигурации.
5. Отделять HTTP-проверки от оценки выполнения задачи. Сравнивать точный текст/SHA256, а не длины или похожие названия. До реализации телеметрии в приложении измерять token counts и finish reason через нативную диагностику.

## Важно: прогрев исследуемым prompt

Для контролируемого исследования Sampling **использовать в `setup()` точно тот же prompt, что и в измеряемых итерациях**. Сохранять модель, роли сообщений, системные инструкции, конфигурацию контекста и параметры прогрева неизменными. Запрос прогрева не включается в измеряемые итерации. Не использовать посторонний запрос `Reply with OK.`, кроме экспериментов, где специально исследуется смена prompt.

В EXP-01d при Temperature=0 и Seed=42 воспроизведены два устойчивых SHA256 в зависимости от того, предшествовал ли измерению другой prompt или повтор исследуемого prompt. Среднее время нативного Prompt Evaluation изменилось с 313,10 до 64,07 мс (4,89 раза). Это согласуется с переиспользованием префикса контекста / KV Cache, но не доказывает конкретный внутренний механизм и не гарантирует идентичность ответов любого runtime.

Прогретая модель и прогретый prompt — разные условия. В 01.7 отдельно измерять cold model loading, warm model с другим prompt и repeated-prompt inference. Прогрев тем же prompt — средство контроля условий эксперимента, а не требование дублировать каждый production-запрос.

## Baseline и матрицы

| Параметр | Baseline | Проверенные значения |
|---|---:|---|
| Temperature | 0,8 | 0; 0,3; 0,8; 1,5 |
| TopK | 40 | 1; 10; 40; 100 |
| TopP | 0,9 | 0,2; 0,5; 0,9; 1,0 |
| Seed | 42 | 42; 42; 123 в отдельной серии |
| MaxOutputTokens | 128 | 32; 128; 512 на техническом prompt |
| ContextLength | 4096 | фиксирован в этих экспериментах |

Temperature, TopK и TopP — по восемь измерений: четыре значения с Seed 42, затем четыре с Seed 123. Seed и MaxOutputTokens — по три. Setup вне матрицы измерений. Порядок запусков не рандомизирован. Изначальный Temperature использовал посторонний warmup, оптимизированный и последующие сценарии — исследуемый prompt.

## Запросы

**Исходный творческий (EXP-01 — EXP-01d):**

```text
Suggest five original names for a .NET AI assistant
for an enterprise document management system.

Provide a short explanation for each name.
Answer in English.
```

**Оптимизированный (EXP-01e — EXP-04):**

```text
Suggest exactly five original names for a .NET AI assistant
for an enterprise document management system.

Format each line as:
Name - explanation of no more than five words.

No introduction or conclusion.
Answer in English.
```

**Технический (EXP-05):**

```text
Explain Retrieval-Augmented Generation in detail.
Describe its architecture, components, indexing,
retrieval, generation, limitations and practical
application in an enterprise document management system.
```

## Запуск k6

Из корня репозитория, после запуска API и установки k6:

```powershell
$commit = git rev-parse --short HEAD
$experiment = 'Temperature' # TopK, TopP, Seed, MaxOutputTokens
$report = Join-Path $env:TEMP ("generation-{0}-{1}.log" -f $experiment, (Get-Date -Format 'yyyyMMdd-HHmmss'))

Test-NetConnection localhost -Port 5005
k6 run `
    -e BASE_URL=https://localhost:5005 `
    -e MODEL=qwen2.5:3b `
    -e EXPERIMENT=$experiment `
    -e GIT_COMMIT=$commit `
    --log-format raw `
    --console-output $report `
    .\tests\k6\generation-options.js

Get-Content $report
Get-FileHash .\tests\k6\generation-options.js -Algorithm SHA256
git status --short
```

Повторить для каждого сценария. Если setup сообщает HTTP status 0, проверить доступность API и подробности transport/TLS/timeout. В рабочей сессии два сбоя setup устранились запуском остановленного API; это не inference-ошибки и не измеряемые итерации. Не отключать TLS-валидацию; использовать локальный development certificate.

Проверить, что `setup()` использует **prompt сценария** с baseline вместо `Reply with OK.`. JS редактировался в ходе исследования; точный файл не входит в этот документационный снимок. Проверять актуальную реализацию, а не считать HEAD ревизией исторического сценария.

## Воспроизведение диагностики

Дополнительный [скрипт диагностики](reproduce-diagnostics.ps1) воспроизводит последовательность запросов в нативный Ollama и существующий API: исходный prompt, лимит 128, контекст 4096, Temperature=0 кроме постороннего warmup. Поддерживает Windows PowerShell 5.1 и PowerShell 7 (использует `SHA256.Create()`, а не новый статический `HashData`). Это восстановленный вспомогательный скрипт; автор документации не запускал его против локальных сервисов. Исходные три отчёта получены при ручном запуске PowerShell-диагностики.

```powershell
# Сначала запустить API и Ollama с описанной конфигурацией.
.\docs\research\01-generation-options\reproduce-diagnostics.ps1
```

Ожидаемая **историческая** закономерность, не жёсткий assert: пять native-ответов совпадают, пять ответов приложения соответствуют native-эталону; в двух циклах после постороннего prompt получается другой хеш, а немедленный повтор целевого запроса совпадает с эталоном. Иная модель/runtime может дать другое поведение. Сохранить результат, а не считать отклонение падением теста.

## Метрики и ограничения

- `durationMs` — время HTTP-запроса k6; `waitingMs` — ожидание первого байта HTTP-ответа, не model TTFT при непотоковом API. Общие метрики могут включать setup. Для средних по матрицам использовать только строки измерений.
- Нативные `total_duration`, `prompt_eval_duration`, `eval_duration` в наносекундах (конвертируются в мс); скорость генерации = `eval_count / (eval_duration / 1e9)`. Сравнивать отдельно от wall time приложения.
- Формальная оценка игнорирует пустые строки-разделители, требует пять строк `Name - explanation` и считает слова описаний по пробелам (слово через дефис — одно). Семантическое соответствие/оригинальность не сертифицированы. [evaluation.csv](results/evaluation.csv) содержит оценки и SHA256 по запускам.
- Одна машина, одна модель, один творческий и один технический prompt, одно-два наблюдения на параметр/Seed; без рандомизации, доверительных интервалов и объективных меток качества. Состояние runtime не инструментировалось полностью. Загруженная модель и повторяемый prompt — разные условия; cold-load здесь не измерялся.
- В 01.7 фиксировать фактическую идентичность модели, входные/выходные токены, причину завершения, load/prefill/decode, throughput, streaming TTFT и правила контекста. Сравнить Qwen2.5:3b и Qwen3.5:9b при явных настройках thinking (где поддерживаются), сопоставимых бюджетах и оценках; отмечать различия размера и квантизации моделей. Не смешивать reasoning-токены и символы видимого ответа.

## Источники

- [Документация сервера llama.cpp — cache_prompt и параметры sampler](https://github.com/ggml-org/llama.cpp/blob/master/tools/server/README.md): возможные численные различия при переиспользовании кеша; описание upstream не доказывает конкретный механизм Ollama runner.
- [Tree of Thoughts: Deliberate Problem Solving with Large Language Models](https://arxiv.org/abs/2305.10601) (Yao et al., 2023): факультатив по явному поиску вариантов рассуждения.
