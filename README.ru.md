# Agentic AI Lab

Учебно-практическая лаборатория на .NET для разработки локальных AI-агентов, интеллектуальных workflows и систем работы со знаниями.

## Текущее состояние

- ASP.NET Core Web API на .NET 9.
- Классический Swagger UI на Swashbuckle.AspNetCore.
- Health endpoint для smoke-тестов.
- Интеграционные тесты API и Swagger-документа.
- GitHub Actions CI: restore, build, test.

## Технологический стек

- .NET 9
- ASP.NET Core Web API
- Swashbuckle.AspNetCore
- xUnit v3
- GitHub Actions

## Запуск

Требуется .NET 9 SDK.

```powershell
dotnet --info
dotnet restore AgenticAI.sln
dotnet build AgenticAI.sln
dotnet test AgenticAI.sln
dotnet run --project src/AgenticAI.Api
```

Swagger UI: `https://localhost:5005/swagger`.

Проверка API: `GET /api/health`.

## Локальная AI-инфраструктура

Inference Host — отдельный компьютер с Ollama. Интеграцию провайдера и конфигурацию моделей добавим отдельным этапом. Не добавлять в Git модели, частные датасеты, API-ключи и локальные секреты.

## Ветки

- `main` — стабильные контрольные точки.
- `develop` — интеграционная ветка разработки.
- `feature/*` — отдельные задачи.

## CI

GitHub Actions выполняет restore, build и test при push и Pull Request в `main` и `develop`. Деплоя нет.

## Ближайшие этапы

1. Инициализация репозитория и проверка CI.
2. Перенос Chat API из PoC.
3. Перенос Support Classification API из PoC.
4. Выделение конфигурации Ollama и `IChatClient`.
5. Тестирование контрактов и обработки ошибок.
6. Начало реализации AI Agents и Workflows.
