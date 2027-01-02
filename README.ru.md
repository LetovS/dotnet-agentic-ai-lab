# Agentic AI Lab

Учебно-практическая лаборатория на .NET для разработки локальных AI-агентов, интеллектуальных workflows и систем работы со знаниями.

[English version](README.md) · [Дорожная карта](ROADMAP.ru.md) · [Правила разработки](CONTRIBUTING.md)

## Текущее состояние — LLM Fundamentals

Этапы **01.1–01.6 завершены**. Измерения и офлайн-анализ **01.7 — Baseline Benchmark** завершены в исследовательской ветке (Issue #15); финальную локальную/CI-приёмку и merge необходимо подтвердить. Последний ранее подтверждённый merge — PR #14 (Issue #13), commit `8180f3feaee7732456f4be487ce354bf3d111a5a`.

- ASP.NET Core Web API на `net9.0`, классический Swagger UI в Development.
- Четыре endpoint текстовой генерации: одиночный запрос и stateless-диалог, каждый с Buffered JSON и Streaming SSE.
- Валидация контрактов, необязательные Generation Options и серверная настройка контекста Ollama.
- Компонуемый `IChatClient` Pipeline: Deadline, Cancellation, ограниченный Buffered Retry, типизация отказов и валидация ответов провайдера.
- Единые контракты HTTP ProblemDetails и терминального SSE error; автоматический Retry для Streaming отсутствует.
- Локальный CPU inference на `qwen2.5:3b`; в последнем исследовании API и Ollama работали на одном ПК. Отдельный inference host в LAN также поддерживается настройками.
- Детерминированные unit-, HTTP integration- и транспортные тесты, отдельный Controlled HTTP Fault Server для экспериментов. Автоматические тесты не требуют запуска Ollama.
- GitHub Actions CI и PowerShell-автоматизация Issue, Branch, Commit, PR. Деплоя нет.

| Подтверждённая контрольная точка | Результат |
|---|---:|
| Автоматические тесты при приёмке 01.6 | 345 PASS |
| Новые тесты за Reliability | 162 |
| Повторный Reliability Regression | 84/84 запусков сценариев PASS |
| Исследование Streaming | 36 запросов, 9 измеренных пар |
| Fault Injection | 49/49 проверок контракта PASS, 14 отчётов |
| Baseline Benchmark | 230 запросов основных серий, 125 измерений, 40/40 сопоставимых прикладных пар |

Негативный Fault Injection считается пройденным, когда наблюдается ожидаемый контракт отказа, а не обязательно HTTP 200. Это исторические результаты локальной приёмки, не текущий статус CI, процент покрытия кода или Production SLA.

> **Поддержка платформы:** .NET 9 временно сохранён после окончания поддержки 10 ноября 2026 года. Переход на .NET 10 LTS остаётся открытой задачей P0 (`00.5` Roadmap). Лаборатория ещё не является готовой к промышленной эксплуатации агентной платформой.

## Документация и исследования

| Тема | EN | RU |
|---|---|---|
| Roadmap | [Подробный план](ROADMAP.md) | [Обзор](ROADMAP.ru.md) |
| Generation Options | [Исследование](docs/research/01-generation-options/README.md) | [Исследование](docs/research/01-generation-options/README.ru.md) |
| Ментальные модели LLM | [Заметки](docs/research/01-generation-options/mental-models.md) | [Заметки](docs/research/01-generation-options/mental-models.ru.md) |
| Streaming | [Исследование](docs/research/02-streaming/README.md) | [Исследование](docs/research/02-streaming/README.ru.md) |
| Reliability | [Исследование](docs/research/03-reliability/README.md) | [Исследование](docs/research/03-reliability/README.ru.md) |
| Reliability Experiments | [Воспроизведение](docs/research/03-reliability/reproduction.md) | [Воспроизведение](docs/research/03-reliability/reproduction.ru.md) |
| Baseline Benchmark | [Исследование](docs/research/04-baseline-benchmark/README.md) | [Исследование](docs/research/04-baseline-benchmark/README.ru.md) |
| Benchmark Reproduction | [Инструкция](docs/research/04-baseline-benchmark/reproduction.md) | [Инструкция](docs/research/04-baseline-benchmark/reproduction.ru.md) |
| Reliability Engineering | [Шпаргалка](docs/cheatsheets/reliability-cheatsheet.md) | [Шпаргалка](docs/cheatsheets/reliability-cheatsheet.ru.md) |
| Автоматизация репозитория | [Workflow](scripts/github/README.md) | [Workflow](scripts/github/README.ru.md) |

Также см. [правила разработки](CONTRIBUTING.md) и [манифест доказательной базы Reliability](docs/research/03-reliability/evidence/manifest.json). Исследования сохраняют исторические условия экспериментов; текущее поведение приложения описано здесь и в исходниках.

## Технологический стек

- .NET 9 (временно; миграция на .NET 10 LTS отслеживается в `00.5`)
- ASP.NET Core Web API
- Microsoft.Extensions.AI 10.8.0 / `IChatClient`
- Ollama / OllamaSharp 5.5.3
- Swashbuckle.AspNetCore 9.0.6
- xUnit v3 4.0.4 / Microsoft Testing Platform
- PowerShell 7.4+, GitHub CLI, GitHub Actions
- k6, PowerShell measurement harnesses и .NET HTTP Fault Server

## Запуск

Для нативного Microsoft Testing Platform runner (`global.json`) используем SDK .NET 10, а для трёх проектов — поддержку target/runtime .NET 9. CI устанавливает оба SDK. Для скриптов workflow и Reliability нужен PowerShell 7.4+. Для реальных запросов установите Ollama и модель `qwen2.5:3b` (`ollama pull qwen2.5:3b`, если модель отсутствует). Не запускайте второй Ollama listener при уже работающем первом.

```powershell
dotnet --info
dotnet restore AgenticAI.sln
dotnet build AgenticAI.sln --configuration Release --no-restore
dotnet test --solution AgenticAI.sln --configuration Release --no-build --no-restore

# Start Ollama first for live chat requests:
ollama list
ollama ps
dotnet run --project src/AgenticAI.Api
```

Development launch profile: `https://localhost:5005/swagger` (при необходимости доверьте локальный dev-сертификат HTTPS через `dotnet dev-certs https --trust` на Windows). Swagger доступен только в Development. Для локальных Fault Injection Experiments с Environment=Production используется HTTP loopback, порт 5006; см. инструкцию воспроизведения.

Проверка API: `GET /api/health`. Она подтверждает ответ самого API, но не готовность Ollama или выбранной модели. Автоматические тесты используют test doubles, а не реальную модель.

## Chat API

Все четыре chat endpoint используют POST и поддерживают одинаковые необязательные параметры генерации.

| Path | Запрос | Успешный ответ |
|---|---|---|
| `/api/chat` | `message`, необязательные `options` | JSON `response` |
| `/api/chat/conversation` | `messages`, необязательные `options` | JSON `response` |
| `/api/chat/stream` | `message`, необязательные `options` | SSE |
| `/api/chat/conversation/stream` | `messages`, необязательные `options` | SSE |

Buffered-контракт одиночного сообщения из 01.2 сохранён.

### Запрос

```json
{
  "message": "What is an AI agent?"
}
```

### Успешный ответ (`200 OK`)

```json
{
  "response": "An AI agent is..."
}
```

Если `message` отсутствует, равен `null`, пустой строке или содержит только пробелы, API возвращает `400 Bad Request` с объектом `ValidationProblemDetails`.

Пример вызова из PowerShell. Перед запросом запусти API и убедись, что настроенные Ollama endpoint и модель доступны:

```powershell
$payload = @{ message = "What is an AI agent?" } | ConvertTo-Json

Invoke-RestMethod `
    -Uri "https://localhost:5005/api/chat" `
    -Method Post `
    -ContentType "application/json" `
    -Body $payload
```

Автоматические тесты используют `FakeChatClient` для Application/HTTP и управляемый транспорт провайдера для инфраструктурных тестов и регресса полного Pipeline. Для ручного smoke test нужны доступный Ollama endpoint и модель. Единая обработка отказов провайдера реализована в 01.6 (см. ниже).


### Диалог с историей (01.3) — `POST /api/chat/conversation`

Клиент передаёт всю релевантную историю в исходном порядке, завершая её текущим вопросом пользователя:

```json
{
  "messages": [
    { "role": "system", "content": "Отвечай кратко на русском языке." },
    { "role": "user", "content": "Меня зовут Сергей. Я изучаю AI Agents." },
    { "role": "assistant", "content": "Привет, Сергей!" },
    { "role": "user", "content": "Как меня зовут и что я изучаю?" }
  ]
}
```

Пример успешного ответа (`200 OK`):

```json
{
  "response": "Тебя зовут Сергей, и ты изучаешь AI Agents."
}
```

| Правило | Ограничение |
|---|---|
| `messages` | Обязательная коллекция из 1–20 сообщений без `null`-элементов |
| `role` | Строго `system`, `user` или `assistant` в нижнем регистре |
| `content` | Непустая строка; не более 4 000 кодовых единиц UTF-16 на сообщение |
| Суммарная длина содержимого | Не более 8 000 кодовых единиц UTF-16 |
| System message | Необязательное; максимум одно, только на первой позиции |
| Последнее сообщение | Обязательно `user` |

Нарушение контракта приводит к `400 Bad Request` с `ValidationProblemDetails` до обращения к провайдеру. Строгое чередование `user` и `assistant` не требуется. Ограничения длины строк учебные: они не эквивалентны количеству токенов и не гарантируют попадание в контекстное окно модели.

**Архитектурные решения:**

- Stateless API: историю формирует и передаёт клиент. Хранение истории, `ConversationId` и долговременная память пока не реализованы.
- Порядок сообщений имеет семантический смысл: API проверяет контракт, не переставляет и не исправляет историю неявно.
- HTTP DTO преобразуется во внутренние `ConversationMessage`/`ConversationRole`, а затем в `ChatMessage`/`ChatRole` из Microsoft.Extensions.AI. Оба Buffered endpoint используют общую реализацию сервиса и возвращают `ChatResponseDto`; Streaming переиспользует контракты запроса.
- История передаётся в рамках одной логической chat-операции с передачей `CancellationToken`. Ограниченный Buffered Retry может выполнить дополнительные вызовы провайдера. Роль `tool` и вызовы инструментов будут изучаться на этапе 03.
- Системные инструкции и подготовленные сообщения `assistant` разрешены в учебном контракте. Они не являются доказательством реального предыдущего ответа модели или основанием для авторизации. В корпоративном агенте привилегированные инструкции, доверенный контекст и разрешения на действия должны контролироваться сервером.
- Обогащение контекста позволяет передавать модели дополнительные знания без изменения её весов, но не гарантирует достоверность и не сохраняет эти знания автоматически между запросами. Ручной эксперимент с объяснением RAG — качественное наблюдение, а не реализация RAG или полноценная оценка модели.

### Параметры генерации (01.4)

Все четыре chat endpoint принимают необязательный объект `options`. Пример для одиночного запроса:

```json
{
  "message": "Suggest five names for a document assistant.",
  "options": {
    "temperature": 0.8,
    "topP": 0.9,
    "topK": 40,
    "maxOutputTokens": 128,
    "seed": 42
  }
}
```

| Поле | Допустимый диапазон (включительно) |
|---|---|
| `temperature` | 0–2 |
| `topP` | 0,01–1 |
| `topK` | 1–100 |
| `maxOutputTokens` | 1–1024 |
| `seed` | 0–2147483647 |

Все поля необязательны. Отсутствие `options`, `null` или `{}` не задают пользовательских override; явно заданный ноль для `temperature` и `seed` сохраняется. Некорректные параметры отклоняются с HTTP 400. Ограничения являются контрактом учебного API, а не всеми возможностями Ollama.

`GenerationOptionsDto` преобразуется в независимую от провайдера Application-модель `GenerationOptions`, затем в `ChatOptions` Microsoft.Extensions.AI. Каждый вызов имеет собственные опции. Контекст конфигурируется в `AI:Ollama:ContextLength` (по умолчанию 4096, допустимый диапазон 1024–32768); он передаётся адаптером в `num_ctx` и проверяется при запуске. Это не клиентский параметр, и допустимый диапазон не гарантирует поддержку любого размера каждой моделью.

**Исследование:** [Generation Options — RU](docs/research/01-generation-options/README.ru.md) | [EN](docs/research/01-generation-options/README.md). Хронология, результаты k6, диагностика KV Cache, формальная оценка, воспроизведение и ментальные модели. Измерения параметров выполнены на Qwen2.5:3b; сравнение с Qwen3.5:9b проведено в отдельном [исследовании 01.7](docs/research/04-baseline-benchmark/README.ru.md).

### Streaming (01.5)

Streaming endpoint принимают те же тела запроса, что и Buffered. Сервис возвращает текстовые фрагменты через `IAsyncEnumerable<string>`, API записывает `text/event-stream; charset=utf-8` и выполняет Flush каждого события. Серверное состояние диалога не добавляется.

Пример успешного потока (пустая строка разделяет события):

```text
event: delta
data: {"text":"RAG "}

event: delta
data: {"text":"retrieves context."}

event: completed
data: {}
```

Для чтения нужен HTTP-клиент, поддерживающий потоковый POST. Пример для Windows, PowerShell 7 и curl:

```powershell
$requestPath = Join-Path $env:TEMP ('chat-' + [guid]::NewGuid().ToString('N') + '.json')
try {
    '{"message":"Explain RAG in two short sentences.","options":{"temperature":0,"maxOutputTokens":128}}' |
        Set-Content -LiteralPath $requestPath -Encoding utf8
    curl.exe --silent --show-error --no-buffer `
        --header 'Content-Type: application/json' `
        --header 'Accept: text/event-stream' `
        --data-binary "@$requestPath" `
        'https://localhost:5005/api/chat/stream'
} finally {
    Remove-Item -LiteralPath $requestPath -ErrorAction SilentlyContinue
}
```

Delta — доставленный текстовый фрагмент, не обязательно токен модели. При реконструкции текста сохраняем пробелы. Успех требует `completed`; неожиданный EOF, локальная отмена или терминальный `error` не являются успешным завершением. Одного HTTP 200 недостаточно. Браузерный `EventSource` напрямую не подходит для этих POST endpoint — нужен потоковый POST-клиент.

[Исследование Streaming](docs/research/02-streaming/README.ru.md): во всех 9 измеренных парах тексты совпали в заданной конфигурации. В основных сериях ожидание первого текста сократилось примерно на 99%, а полное время осталось сопоставимым (средние Streaming немного больше). Это наблюдаемый клиентом TTFC, не TTFT модели и не tokens/sec; универсальный выигрыш производительности не доказан.

### Reliability (01.6)

Валидация запроса выполняется до обращения к провайдеру. Известные отказы преобразуются в прикладные исключения; до начала HTTP-ответа `IExceptionHandler` возвращает ProblemDetails с `code` и `traceId`.

| Error code | HTTP до начала ответа |
|---|---:|
| `provider_unavailable` | 503 |
| `model_unavailable` | 503 |
| `provider_overloaded` | 503 |
| `provider_timeout` | 504 |
| `invalid_provider_response` | 502 |
| `provider_error` | 502 |
| `internal_error` | 500 |

Некорректный контракт запроса — HTTP 400 `ValidationProblemDetails`. После начала Streaming нельзя изменить HTTP-статус; вместо этого, если соединение ещё доступно для записи, отправляется терминальный SSE error:

```text
event: error
data: {"code":"provider_timeout","message":"LLM generation timed out.","traceId":"..."}
```

После него `completed` не отправляется. Отключившийся клиент может вообще не получить терминальное событие. В проверенных сценариях публичные ошибки не раскрывают внутренние детали исключений; безопасность серверных логов требует отдельной работы.

Deadline охватывает все попытки и задержки Retry в рамках операции `IChatClient`. Connect Timeout настраивается отдельно. Cancellation передаётся в транспорт провайдера; точное время остановки вычислений реальной модели не установлено. Buffered Retry разрешён только при HTTP 503 от непосредственной Ollama или подтверждённой ConnectionRefused. Для 429, Timeout, Caller Cancellation, некорректного ответа, отсутствующей модели, неизвестной транспортной ошибки и Streaming автоматического Retry нет. Ограничения — в [отчёте](docs/research/03-reliability/README.ru.md).

## Архитектура

Это один проект приложения с логическими слоями и отдельной границей тестов/экспериментов, а не распределённая агентная система. Прикладная логика зависит от `IChatClient`; формат Ollama и классификация её отказов остаются в Infrastructure.

```text
HTTP Controller / ProblemDetails / SSE
    -> IChatService / ChatService
    -> IChatClient (singleton)
       -> TimeoutChatClient
       -> RetryChatClient (OllamaRetryPolicy)
       -> ConfigureOptions (num_ctx)
       -> OllamaExceptionMappingChatClient
       -> OllamaResponseValidationChatClient
       -> OllamaApiClient (+ JSON converter)
       -> HttpClient
       -> OllamaErrorResponseHandler
       -> SocketsHttpHandler
       -> Ollama
```

`IChatService` — scoped; настроенный chat pipeline и keyed HTTP transport — singleton, управляемые DI. Timeout Decorator владеет Deadline операции, Retry не создаёт независимый бюджет каждой попытки. Приложение проверяет непустой текст, адаптер провайдера — завершённость потока. Точные lifetime/disposal semantics см. в коде.

```text
src/AgenticAI.Api/
  Application/Chat/         service, messages, options, typed LLM exceptions
  Contracts/Chat/           HTTP DTOs and limits
  Controllers/              health and chat endpoints
  DI/                       validated options and provider registration
  ErrorHandling/            HTTP error catalog and handlers
  Infrastructure/Ollama/    provider mapping, wire validation, transport
  Infrastructure/Reliability/  deadline and retry decorators
  Options/                  server configuration
tests/AgenticAI.Api.Tests/  unit, integration, transport and regression tests
tests/experiments/          streaming/reliability/cancellation + OllamaFaultServer
tests/k6/                   generation options experiments
scripts/github/             repository workflow automation
docs/research/              research, reproduction, raw and derived evidence
docs/cheatsheets/            reusable engineering notes
```

## Проверка реализации

- Unit- и HTTP integration-тесты используют `FakeChatClient` для изоляции Application и API-контрактов.
- Управляемый `HttpMessageHandler` и зависающие потоки проверяют реальный адаптер Ollama, Cancellation, ошибки протокола, Retry и освобождение ресурсов.
- `ReliabilityApiFactory` подменяет keyed transport провайдера, сохраняя реальный DI Pipeline приложения. Регресс из 28 сценариев дополнительно повторён трижды.
- External Fault Injection использует отдельный loopback HTTP-сервис `tests/experiments/OllamaFaultServer`, PowerShell harnesses и эксперименты с реальной Ollama. Fault Server не является runtime-зависимостью API.

Исторические доказательства храним отдельно от новых измерений. Для 14 исходных отчётов Reliability сохраняем точные байты, включая исходный CRLF; локальный `.gitattributes` в evidence отключает текстовую нормализацию `reliability-*.json`, чтобы SHA256 манифеста совпадали после Git checkout.

### Соглашения по тестированию

Используем AAA (Arrange–Act–Assert). Простые `[Theory]` с количеством коротких сценариев до пяти оставляем в `InlineData`. Объёмные и сложные сценарии выносим в специализированные классы `TestData` с типизированным `TheoryData` и `ClassData` (например, `TestData/Chat/InvalidConversationRequestData.cs`). Для генерируемых наборов при необходимости используем `MemberData`. Тестовые данные должны быть явными и детерминированными. Для обычной отмены тестов используем `TestContext.Current.CancellationToken`; независимый ограниченный по времени cleanup может использовать отдельный токен. Качество генерации реальной модели оценивается отдельно.

## Настройка рабочей станции

Инструкция для рабочих машин под Windows.

### PowerShell 7

Установите PowerShell 7 через WinGet:

```powershell
winget install --id Microsoft.PowerShell --exact --source winget
```

Закройте и заново откройте Windows Terminal, затем запустите PowerShell 7:

```powershell
pwsh
$PSVersionTable
```

Проверьте, что `PSEdition` равен `Core`, а `PSVersion` начинается с `7.`. Windows PowerShell 5.1 остаётся установленным параллельно: `pwsh` запускает PowerShell 7, а `powershell.exe` — Windows PowerShell 5.1.

### GitHub CLI

Установите GitHub CLI:

```powershell
winget install --id GitHub.cli --exact --source winget
```

Закройте и заново откройте терминал, затем выполните авторизацию:

```powershell
gh --version
gh auth login
```

В мастере выберите `GitHub.com`, `HTTPS` и `Login with a web browser`. После входа в браузере проверьте сессию GitHub CLI. Если Git Credential Manager уже настроен для Git HTTPS на Windows, сохраните его:

```powershell
gh auth status
git config --show-origin --get-all credential.helper
```

Авторизация `gh` и учётные данные Git HTTPS — разные механизмы. Не вызывайте `gh auth setup-git` только ради работы скриптов: команда может изменить текущую конфигурацию credential helper. Из корня репозитория проверьте удалённый remote:

```powershell
gh repo view --json nameWithOwner,url,isPrivate
```

Ожидаемый репозиторий — `dotnet-agentic-ai-lab`, а `isPrivate` должен быть `true`.

### Политика выполнения PowerShell

Проверить текущие политики и области их действия:

```powershell
Get-ExecutionPolicy -List
```

Для доверенного скрипта, который блокируется локальной политикой, разрешите запуск **только в текущем процессе PowerShell**:

```powershell
Set-ExecutionPolicy `
    -Scope Process `
    -ExecutionPolicy Bypass `
    -Force
```

Настройка действует только до закрытия окна PowerShell. В новом сеансе команду нужно выполнить заново.

Если доверенный файл из интернета имеет метку блокировки, снимите её только с этого файла:

```powershell
Unblock-File -Path .\scripts\github\Initialize-GitHubMetadata.ps1
```

`Unblock-File` удаляет метку зоны Интернета, но не меняет Execution Policy. Используйте его только для файлов из доверенных источников.

Не устанавливайте `Unrestricted` или `Bypass` глобально (`CurrentUser` или `LocalMachine`). Если `MachinePolicy` или `UserPolicy` заданы через Group Policy, они имеют приоритет; следуйте политикам организации.

Предварительная проверка GitHub metadata:

```powershell
.\scripts\github\Initialize-GitHubMetadata.ps1 -WhatIf
```

Если план корректен, запустите скрипт без `-WhatIf`:

```powershell
.\scripts\github\Initialize-GitHubMetadata.ps1
```

## Локальная AI-инфраструктура и конфигурация

Конфигурация по умолчанию рассчитана на API и Ollama на одном ПК. Для отдельного inference host используем доступный адрес в LAN вместо loopback. В `appsettings.json` находятся несекретные серверные настройки:

```json
{
  "AI": {
    "Ollama": {
      "Endpoint": "http://127.0.0.1:11434",
      "Model": "qwen2.5:3b",
      "ContextLength": 4096
    },
    "Reliability": {
      "RequestTimeoutSeconds": 180,
      "ConnectTimeoutSeconds": 5,
      "MaxRetries": 1,
      "RetryDelayMilliseconds": 250
    }
  }
}
```

| Параметр | Default | Диапазон включительно |
|---|---:|---:|
| `AI:Ollama:ContextLength` | 4096 | 1024–32768 |
| `AI:Reliability:RequestTimeoutSeconds` | 180 | 1–900 |
| `AI:Reliability:ConnectTimeoutSeconds` | 5 | 1–60 |
| `AI:Reliability:MaxRetries` | 1 | 0–2 |
| `AI:Reliability:RetryDelayMilliseconds` | 250 | 1–5000 |

`ConnectTimeoutSeconds` не должен превышать `RequestTimeoutSeconds`. Endpoint — абсолютный HTTP/HTTPS URL; модель непустая. Обе секции валидируются при запуске. `HttpClient.Timeout` отключён; Deadline операции кооперативный и не является точным ограничением полной длительности HTTP-ответа.

Переопределение до запуска API, например:

```powershell
$env:AI__Ollama__Endpoint = 'http://127.0.0.1:11434'
$env:AI__Ollama__Model = 'qwen2.5:3b'
$env:AI__Ollama__ContextLength = '4096'
$env:AI__Reliability__RequestTimeoutSeconds = '180'
$env:AI__Reliability__ConnectTimeoutSeconds = '5'
$env:AI__Reliability__MaxRetries = '1'
$env:AI__Reliability__RetryDelayMilliseconds = '250'
```

При изменении зарегистрированного провайдера/модели или Reliability-конфигурации перезапускаем приложение. Аргументы harness с описанием конфигурации не меняют настройки работающего API. Для LAN заменяем endpoint доступным адресом, ограничиваем listener и сетевой доступ доверенными клиентами. Fault Server оставляем на loopback. Секреты храним в User Secrets или подходящем хранилище; не добавляем в Git ключи, пароли и бинарные файлы моделей.

Историческое окружение исследования: Windows, Ryzen 5 5600, 32 GB RAM, CPU inference, Ollama 0.40.3 и `qwen2.5:3b` (model ID `357c53fb659c`, context 4096 для измерений Reliability). Текущее состояние runner проверяем отдельно (`ollama --version`, `ollama list`, `ollama ps`). В последующем [исследовании 01.7](docs/research/04-baseline-benchmark/README.ru.md) все основные измерения выполнены на Ollama 0.40.26; сравнивались Qwen2.5:3b и Qwen3.5:9b (Thinking ON/OFF).

## Работа с репозиторием

`main` — стабильная релизная ветка; `develop` — интеграционная. Реализацию Roadmap обычно ведём в ветке, связанной с Issue, через squash PR в `develop`; после merge закрываем Issue, если целевая ветка не default. См. [правила разработки](CONTRIBUTING.md).

Используем существующий [PowerShell workflow](scripts/github/README.ru.md) из корня репозитория в авторизованной сессии `pwsh`. `Start-RoadmapStage.ps1` подготавливает этап; `New-StageCommit.ps1` валидирует и коммитит явно staged-файлы; `Publish-RoadmapStage.ps1` выполняет Push и создаёт/переиспользует Draft PR; `Complete-RoadmapStage.ps1` выполняет локальные и удалённые проверки и запрашивает подтверждение merge. `Get-RoadmapStageStatus.ps1` показывает фактическое состояние Issue/PR, в том числе из `develop` по номеру Issue.

Скрипты не обходят CI, правила веток и ревью. `New-StageCommit.ps1` требует открытый Issue и рабочую ветку; он не предназначен для произвольного документационного коммита непосредственно в `develop`.

## CI

GitHub Actions выполняет restore, build и test при push и Pull Request в `main` и `develop`. Деплоя нет.

## Ближайшие этапы

- **01.7 — Baseline Benchmark**: [отчёт и воспроизводимый анализ](docs/research/04-baseline-benchmark/README.ru.md) подготовлены; подтвердить локальную/CI-приёмку, merge PR и закрытие Issue #15.
- **00.5 — Переход на .NET 10 LTS** остаётся P0. Выполнить отдельным проверяемым изменением; фиксировать версию платформы/runtime в benchmark и не смешивать baseline неявно.
- **02 — Structured Output and Classification**, затем tools, agents, workflows и retrieval. Это запланированные возможности, не реализованная функциональность.

[Ретроспектива и технический долг](ROADMAP.ru.md#ретроспектива-после-017) описывают оставшиеся инженерные задачи.
