# Agentic AI Lab

Учебно-практическая лаборатория на .NET для разработки локальных AI-агентов, интеллектуальных workflows и систем работы со знаниями.

## Текущее состояние

- ASP.NET Core Web API на .NET 9 (временно).
- Классический Swagger UI на Swashbuckle.AspNetCore.
- Реализован `POST /api/chat`: принимает одно пользовательское сообщение и возвращает текст ответа через `IChatService` и независимую от провайдера абстракцию `IChatClient`.
- Реализован `POST /api/chat/conversation`: принимает упорядоченную историю с ролями `system`, `user` и `assistant`; API не хранит состояние диалога и сохраняет порядок сообщений.
- `[ApiController]` автоматически отклоняет некорректные сообщения и историю диалога с HTTP 400.
- Одиночный запрос и многошаговый диалог проверены на реальной модели `qwen2.5:3b`; качество генерации варьируется.
- Unit- и интеграционные тесты проверяют DTO, `ChatService`, HTTP-контракт и Swagger. Для изоляции от инфраструктуры используется `FakeChatClient`; запуск Ollama для автоматических тестов не требуется.
- Ollama работает на отдельном компьютере; модель `qwen2.5:3b` проверялась в CPU-only режиме.
- Оба chat endpoint принимают необязательные параметры генерации; `ContextLength` задаётся отдельно в серверной конфигурации Ollama.
- GitHub Actions CI: restore, build, test.

## Технологический стек

- .NET 9 (temporary; migration to .NET 10 LTS is tracked in ROADMAP.md)
- ASP.NET Core Web API
- Microsoft.Extensions.AI / `IChatClient`
- Ollama / OllamaSharp
- Swashbuckle.AspNetCore
- xUnit v3
- GitHub Actions

## Запуск

Проекты временно используют `net9.0`; установлен SDK .NET 10 для Microsoft Testing Platform (`global.json`), а для запуска нужен совместимый .NET 9 runtime. Переход на .NET 10 LTS отслеживается в `00.5`.

```powershell
dotnet --info
dotnet restore AgenticAI.sln
dotnet build AgenticAI.sln
dotnet test --solution AgenticAI.sln --configuration Release
dotnet run --project src/AgenticAI.Api
```

Swagger UI: `https://localhost:5005/swagger`.

Проверка API: `GET /api/health`.

## Chat API

Непотоковый endpoint для одиночного сообщения: `POST /api/chat`. Контракт этапа 01.2 сохранён без изменений.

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

Автоматические unit- и интеграционные тесты подменяют `IChatClient` на `FakeChatClient`: они проверяют поведение приложения и HTTP-контракт без запуска Ollama. Для ручной проверки реального ответа необходим доступный настроенный Ollama endpoint и загруженная модель. Единая обработка ошибок провайдера запланирована в Roadmap `01.6`.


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
- HTTP DTO преобразуется во внутренние `ConversationMessage`/`ConversationRole`, а затем в `ChatMessage`/`ChatRole` из Microsoft.Extensions.AI. Оба endpoint используют общую реализацию сервиса и возвращают `ChatResponseDto`.
- История передаётся одним вызовом `IChatClient.GetResponseAsync` с передачей `CancellationToken`. Роль `tool` и вызовы инструментов будут изучаться на этапе 03.
- Системные инструкции и подготовленные сообщения `assistant` разрешены в учебном контракте. Они не являются доказательством реального предыдущего ответа модели или основанием для авторизации. В корпоративном агенте привилегированные инструкции, доверенный контекст и разрешения на действия должны контролироваться сервером.
- Обогащение контекста позволяет передавать модели дополнительные знания без изменения её весов, но не гарантирует достоверность и не сохраняет эти знания автоматически между запросами. Ручной эксперимент с объяснением RAG — качественное наблюдение, а не реализация RAG или полноценная оценка модели.

### Параметры генерации (01.4)

Оба endpoint (`POST /api/chat` и `POST /api/chat/conversation`) принимают необязательный объект `options`. Пример для одиночного запроса:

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

**Исследование:** [Generation Options — RU](docs/research/01-generation-options/README.ru.md) | [EN](docs/research/01-generation-options/README.md). Хронология, результаты k6, диагностика KV Cache, формальная оценка, воспроизведение и ментальные модели. Измерения выполнены на Qwen2.5:3b; сравнение с Qwen3.5:9b перенесено в 01.7.

### Соглашения по тестированию

Используем AAA (Arrange–Act–Assert). Простые `[Theory]` с количеством коротких сценариев до пяти оставляем в `InlineData`. Объёмные и сложные сценарии выносим в специализированные классы `TestData` с типизированным `TheoryData` и `ClassData` (например, `TestData/Chat/InvalidConversationRequestData.cs`). Для генерируемых наборов при необходимости используем `MemberData`. Тестовые данные должны быть явными и детерминированными. Автоматические тесты используют `FakeChatClient`; качество генерации реальной модели оценивается отдельно.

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

В мастере выберите `GitHub.com`, `HTTPS` и `Login with a web browser`. После входа в браузере настройте Git на использование учётных данных GitHub CLI и проверьте сессию:

```powershell
gh auth setup-git
gh auth status
```

Из корня репозитория проверьте удалённый remote:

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

## Локальная AI-инфраструктура

Inference Host — отдельный компьютер с Ollama. Провайдер уже подключён через `IChatClient` и `OllamaApiClient`; настройки находятся в секции `AI:Ollama` файла `appsettings.json`:

```json
{
  "AI": {
    "Ollama": {
      "Endpoint": "http://127.0.0.1:11434",
      "Model": "qwen2.5:3b",
      "ContextLength": 4096
    }
  }
}
```

Если API и Ollama работают на разных компьютерах, переопределяй адрес и модель переменными окружения:

```powershell
$env:AI__Ollama__Endpoint = "http://<inference-host>:11434"
$env:AI__Ollama__Model = "qwen2.5:3b"
$env:AI__Ollama__ContextLength = "4096"
```

Endpoint должен быть абсолютным HTTP- или HTTPS-адресом; конфигурация проверяется при запуске приложения. Не зашивать адреса конкретных машин в код. Не добавлять в Git модели, частные датасеты, API-ключи и локальные секреты.

## Ветки

- `main` — стабильные контрольные точки.
- `develop` — интеграционная ветка разработки.
- `feat/*` — отдельные задачи; создаём ветку, связанную с Issue (`gh issue develop <issue> --base develop --name <branch> --checkout`). После merge в `develop` закрываем Issue вручную, если `develop` не является default branch.

## CI

GitHub Actions выполняет restore, build и test при push и Pull Request в `main` и `develop`. Деплоя нет.

## Ближайшие этапы

1. Завершить приёмку `01.4` (Issue #7): проверить изменения документации, Release-регрессию, CI, merge PR и закрытие Issue.
2. Потоковая выдача ответа и корректная отмена запроса (`01.5`).
3. Обработка ошибок и повторов (`01.6`), затем baseline benchmark и сравнение моделей (`01.7`).

Статус закрытия Issue #5 сверяется по GitHub; в исходной дорожной карте приёмка оставалась открытой.


## Roadmap и правила разработки

- [Исследование параметров генерации](docs/research/01-generation-options/README.ru.md) — методика, результаты и ментальные модели.
- [ROADMAP.md](ROADMAP.md) — подробная дорожная карта (EN).
- [ROADMAP.ru.md](ROADMAP.ru.md) — краткая русская версия.
- [CONTRIBUTING.md](CONTRIBUTING.md) — Issues, Pull Requests, Conventional Commits, AAA и правила разработки (EN).
