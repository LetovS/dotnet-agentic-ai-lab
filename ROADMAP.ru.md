# Дорожная карта Agentic AI Lab

Актуальная подробная дорожная карта, критерии завершения этапов и правила работы с GitHub ведутся в [ROADMAP.md](ROADMAP.md) (английская версия — основная для репозитория и портфолио).

## Как пользоваться дорожной картой

- Идентификаторы `00.1`, `01.2` и т. п. — стабильные номера этапов и подэтапов, а не номера GitHub Issues.
- Когда задача готова к реализации, создаём под неё GitHub Issue через шаблон `Roadmap task` или `Research task`.
- В Issue указываем Roadmap ID, цель, границы работ, критерии приёмки и план проверки.
- Не создаём все будущие Issues заранее: открываем задачи по мере приближения соответствующего этапа.
- Реализацию ведём в отдельной ветке от `develop`, связанной с Issue через `gh issue develop`, результат отправляем Pull Request обратно в `develop`.
- Коммиты и заголовки PR оформляем по Conventional Commits. В коммите указываем `Refs #123` и `Roadmap: 01.2`.

## Этапы

| ID | Этап | Результат |
|---|---|---|
| 00 | Project Foundation | Среда, API skeleton, GitHub workflow, переход на поддерживаемый .NET |
| 01 | LLM Fundamentals | Chat API, IChatClient, Ollama, streaming, обработка ошибок и benchmark |
| 02 | Structured Output | Типизированные ответы, классификация и оценка качества |
| 03 | Tools and Function Calling | Контракты инструментов, вызов функций и ограничения безопасности |
| 04 | Microsoft Agent Framework | Первый агент, sessions, middleware и tools |
| 05 | Agent Workflows | Sequential, conditional, parallel workflows и состояние |
| 06 | Human-in-the-Loop | Approval, pause/resume, feedback и аудит |
| 07 | RAG | Ingestion, chunking, embeddings, vector search и citations |
| 08 | Knowledge Graph / KAG | Граф знаний, multi-hop retrieval и сравнение с RAG |
| 09 | Engineering Quality | Observability, evaluation, security и Resource Governance |
| 10 | Portfolio Release | Сквозной Service Desk demo, документация и v1.0.0 |
| ML | Optional ML Track | Отдельные эксперименты с датасетами и адаптацией моделей |

## Текущий прогресс — Stage 01

- [x] `01.1` — интеграция Ollama: `IChatClient`, конфигурация `AI:Ollama` и автоматические тесты.
- [x] `01.2` — Chat API Contract (GitHub Issue #3):
  - [x] `01.2.1` — request/response DTO и валидация.
  - [x] `01.2.2` — `IChatService` и `ChatService` на базе `IChatClient`.
  - [x] `01.2.3` — `POST /api/chat` и передача отмены запроса.
  - [x] `01.2.4` — unit-тесты сервиса с `FakeChatClient`.
  - [x] `01.2.5` — HTTP integration tests и проверка Swagger через `WebApplicationFactory`.
  - [x] `01.2.6` — документация, ручной smoke test с Ollama, merge PR в `develop` и закрытие Issue #3 подтверждены.
- [ ] `01.3` — Conversation Messages (GitHub Issue #5):
  - [x] `01.3.1` — DTO истории диалога и ролей.
  - [x] `01.3.2` — валидация ролей, содержимого, порядка и ограничений; 34 новых теста прошли.
  - [x] `01.3.3` — Application Model, маппинг в `ChatMessage` и общая реализация вызова провайдера.
  - [x] `01.3.4` — `POST /api/chat/conversation`; проверены реальные ответы с учётом истории и системной инструкции.
  - [x] `01.3.5` — unit-тесты ответа, ролей, содержимого, порядка сообщений, передачи токена отмены и неподдерживаемой роли.
  - [ ] `01.3.6` — подготовлены 21 интеграционный сценарий; объёмные JSON-сценарии выносятся в `ClassData`. Подтвердить локальный прогон и коммит.
  - [ ] `01.3.7` — документация подготовлена; позитивный smoke test выполнен. Подтвердить негативные сценарии, регрессию одиночного запроса, итоговую Release-проверку и CI; влить PR и закрыть Issue #5.

Соглашение по тестовым данным: до пяти простых коротких сценариев оставляем в `InlineData`; объёмные и сложные сценарии выносим в типизированные `TheoryData`/`ClassData` в `TestData` соответствующей функциональности. При необходимости используем `MemberData`.

Следующий этап после приёмки `01.3` — `01.4 Generation Options`.

Подробные критерии и дальнейшие этапы находятся в [ROADMAP.md](ROADMAP.md).

## GitHub workflow

1. `ROADMAP.md` определяет, что предстоит сделать.
2. GitHub Issue фиксирует конкретную работу и критерии приёмки.
3. Feature branch создаём из Issue (через GitHub или `gh issue develop <issue> --base develop --name <branch> --checkout`); она содержит реализацию.
4. Pull Request связывает код с Issue, запускает CI и проходит проверку.
5. После merge в `develop` Issue закрывается вручную: GitHub не выполняет auto-close по `Closes #...` для PR, направленных не в default branch.
6. Релизная ветка `develop` вливается в `main` отдельным PR.

Подробные правила коммитов, веток, тестов AAA и секретов находятся в [CONTRIBUTING.md](CONTRIBUTING.md).
