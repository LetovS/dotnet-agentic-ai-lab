# Agentic AI Lab

Учебно-практическая лаборатория на .NET для разработки локальных AI-агентов, интеллектуальных workflows и систем работы со знаниями.

## Текущее состояние

- ASP.NET Core Web API на .NET 9 (временно).
- Классический Swagger UI на Swashbuckle.AspNetCore.
- Реализован `POST /api/chat`: принимает одно пользовательское сообщение и возвращает текст ответа через `IChatService` и независимую от провайдера абстракцию `IChatClient`.
- `[ApiController]` автоматически отклоняет пустые и состоящие из пробелов сообщения с HTTP 400.
- Unit- и интеграционные тесты проверяют DTO, `ChatService`, HTTP-контракт и Swagger. Для изоляции от инфраструктуры используется `FakeChatClient`; запуск Ollama для автоматических тестов не требуется.
- Ollama работает на отдельном компьютере; модель `qwen2.5:3b` проверялась в CPU-only режиме.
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

Требуется .NET 9 SDK (temporary).

```powershell
dotnet --info
dotnet restore AgenticAI.sln
dotnet build AgenticAI.sln
dotnet test AgenticAI.sln
dotnet run --project src/AgenticAI.Api
```

Swagger UI: `https://localhost:5005/swagger`.

Проверка API: `GET /api/health`.

## Chat API

Первый синхронный endpoint для общения с LLM: `POST /api/chat`.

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
      "Model": "qwen2.5:3b"
    }
  }
}
```

Если API и Ollama работают на разных компьютерах, переопределяй адрес и модель переменными окружения:

```powershell
$env:AI__Ollama__Endpoint = "http://<inference-host>:11434"
$env:AI__Ollama__Model = "qwen2.5:3b"
```

Endpoint должен быть абсолютным HTTP- или HTTPS-адресом; конфигурация проверяется при запуске приложения. Не зашивать адреса конкретных машин в код. Не добавлять в Git модели, частные датасеты, API-ключи и локальные секреты.

## Ветки

- `main` — стабильные контрольные точки.
- `develop` — интеграционная ветка разработки.
- `feat/*` — отдельные задачи.

## CI

GitHub Actions выполняет restore, build и test при push и Pull Request в `main` и `develop`. Деплоя нет.

## Ближайшие этапы

1. Завершить приёмку Chat API: выполнить успешный ручной запрос к доступной Ollama и интегрировать PR (`01.2`, Issue #3).
2. Поддержка system/user/assistant и передача истории диалога (`01.3`).
3. Настройка параметров генерации без привязки контроллеров к Ollama (`01.4`).
4. Потоковая выдача ответа и корректная отмена запроса (`01.5`).
5. Обработка ошибок и повторов (`01.6`), затем baseline benchmark (`01.7`).


## Roadmap и правила разработки

- [ROADMAP.md](ROADMAP.md) — подробная дорожная карта (EN).
- [ROADMAP.ru.md](ROADMAP.ru.md) — краткая русская версия.
- [CONTRIBUTING.md](CONTRIBUTING.md) — Issues, Pull Requests, Conventional Commits, AAA и правила разработки (EN).
