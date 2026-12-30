# Agentic AI Lab

Учебно-практическая лаборатория на .NET для разработки локальных AI-агентов, интеллектуальных workflows и систем работы со знаниями.

## Текущее состояние

- ASP.NET Core Web API на .NET 9 (временно).
- Классический Swagger UI на Swashbuckle.AspNetCore.
- Health endpoint для smoke-тестов.
- Интеграционные тесты API и Swagger-документа.
- GitHub Actions CI: restore, build, test.

## Технологический стек

- .NET 9 (temporary; migration to .NET 10 LTS is tracked in ROADMAP.md)
- ASP.NET Core Web API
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

## Локальная AI-инфраструктура

Inference Host — отдельный компьютер с Ollama. Интеграцию провайдера и конфигурацию моделей добавим отдельным этапом. Не добавлять в Git модели, частные датасеты, API-ключи и локальные секреты.

## Ветки

- `main` — стабильные контрольные точки.
- `develop` — интеграционная ветка разработки.
- `feat/*` — отдельные задачи.

## CI

GitHub Actions выполняет restore, build и test при push и Pull Request в `main` и `develop`. Деплоя нет.

## Ближайшие этапы

1. Инициализация репозитория и проверка CI.
2. Перенос Chat API из PoC.
3. Перенос Support Classification API из PoC.
4. Выделение конфигурации Ollama и `IChatClient`.
5. Тестирование контрактов и обработки ошибок.
6. Начало реализации AI Agents и Workflows.


## Roadmap и правила разработки

- [ROADMAP.md](ROADMAP.md) — подробная дорожная карта (EN).
- [ROADMAP.ru.md](ROADMAP.ru.md) — краткая русская версия.
- [CONTRIBUTING.md](CONTRIBUTING.md) — Issues, Pull Requests, Conventional Commits, AAA и правила разработки (EN).
