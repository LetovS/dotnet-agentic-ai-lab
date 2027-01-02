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

Контрольная точка 2027-01-02: **01.1–01.6 завершены; измерения и офлайн-анализ 01.7 готовы** в ветке Issue #15. Финальная локальная/CI-приёмка и merge ещё требуют подтверждения. Ранее подтверждённый merge PR #14, Issue #13 closed, commit `8180f3feaee7732456f4be487ce354bf3d111a5a`.

Foundation: 00.1–00.3 выполнены; 00.4 остаётся открытым до явной проверки всех удалённых правил/metadata (DEV-01 workflow уже применён на реальном PR). 00.5 — миграция на .NET 10 LTS — открытая задача P0.

- [x] `01.1` — интеграция Ollama: `IChatClient`, конфигурация `AI:Ollama` и автоматические тесты.
- [x] `01.2` — Chat API Contract (GitHub Issue #3):
  - [x] `01.2.1` — request/response DTO и валидация.
  - [x] `01.2.2` — `IChatService` и `ChatService` на базе `IChatClient`.
  - [x] `01.2.3` — `POST /api/chat` и передача отмены запроса.
  - [x] `01.2.4` — unit-тесты сервиса с `FakeChatClient`.
  - [x] `01.2.5` — HTTP integration tests и проверка Swagger через `WebApplicationFactory`.
  - [x] `01.2.6` — документация, ручной smoke test с Ollama, merge PR в `develop` и закрытие Issue #3 подтверждены.
- [x] `01.3` — Conversation Messages (GitHub Issue #5):
  - [x] `01.3.1` — DTO истории диалога и ролей.
  - [x] `01.3.2` — валидация ролей, содержимого, порядка и ограничений; 34 новых теста прошли.
  - [x] `01.3.3` — Application Model, маппинг в `ChatMessage` и общая реализация вызова провайдера.
  - [x] `01.3.4` — `POST /api/chat/conversation`; проверены реальные ответы с учётом истории и системной инструкции.
  - [x] `01.3.5` — unit-тесты ответа, ролей, содержимого, порядка сообщений, передачи токена отмены и неподдерживаемой роли.
  - [x] `01.3.6` — Swagger, валидные и невалидные истории и лимиты; объёмные JSON-сценарии в `ClassData`, тесты входят в принятый регресс.
  - [x] `01.3.7` — проверка реального диалога и системной инструкции, негативные сценарии и регресс одиночного запроса, merge в `develop` и закрытие Issue #5 подтверждены.

- [x] `01.4` — Generation Options (GitHub Issue #7):
  - [x] `01.4.1` — необязательный DTO параметров, диапазоны, оба endpoint.
  - [x] `01.4.2` — 27 сценариев валидации DTO.
  - [x] `01.4.3` — Application Model, маппинг в `ChatOptions`, сохранение старых вызовов.
  - [x] `01.4.4` — серверный `ContextLength`, адаптер Ollama, тесты wire contract и конфигурации; 4096/8192 проверены на модели.
  - [x] `01.4.5` — unit-тесты маппинга, null/zero и изоляции вызовов.
  - [x] `01.4.6` — 30 HTTP/Swagger integration сценариев.
  - [x] `01.4.7` — [исследование Qwen2.5:3b](docs/research/01-generation-options/README.ru.md): Temperature, TopK, TopP, Seed, MaxOutputTokens, воспроизводимость, KV Cache, prompt optimization и формальная оценка.
  - [x] `01.4.8` — двуязычное исследование, методология и evidence, финальная проверка, merge в `develop` и закрытие Issue #7 подтверждены.
- [x] `01.5` — Streaming (Issue #9): одиночный и диалоговый SSE endpoints, общие контракты, Cancellation, интеграционные тесты; PR влит, Issue закрыт.
  - [x] `01.5.7` — [Streaming Experiments](docs/research/02-streaming/README.ru.md): 36 запросов, из них 18 warmup, 9 измеренных пар с точным совпадением текста. TTFC и Total измерены отдельно, provider token timing не измерялся.
- [x] `01.6` — Reliability ([Issue #13](https://github.com/LetovS/dotnet-agentic-ai-lab/issues/13), [PR #14](https://github.com/LetovS/dotnet-agentic-ai-lab/pull/14)): контракты отказов и компонуемый Pipeline, merge в `develop`.
  - [x] `01.6.1` — Failure Contract & Design: типы отказов, семантика Retry/Cancellation, контракты HTTP/SSE.
  - [x] `01.6.2` — Reliability Options: валидация Deadline, Connect Timeout, количества Retry и задержки.
  - [x] `01.6.3` — Provider Failure Mapping: преобразование известных отказов транспорта/провайдера; неожиданные исключения отдельно.
  - [x] `01.6.4` — Timeout & Cancellation: общий Deadline, linked cancellation, отменяемое чтение error body; RED/GREEN при обновлении OllamaSharp 5.5.0 → 5.5.3.
  - [x] `01.6.5` — Response Validation: JSON, completion marker, непустой текст и завершённость потока.
  - [x] `01.6.6` — Bounded Retry: Buffered только для подтверждённой ConnectionRefused или прямого HTTP 503; Streaming без автоматического Retry.
  - [x] `01.6.7` — HTTP & SSE Error Handling: ProblemDetails до начала ответа, терминальный SSE error после начала; Caller Cancellation отдельно.
  - [x] `01.6.8` — Reliability Regression: всего 345 тестов PASS; три дополнительных запуска 28 сценариев (84/84).
  - [x] `01.6.9` — Fault Injection Experiments: 49/49 проверок в 14 отчётах; реальные и контролируемые отказы, Recovery, Cancellation и подсчёт Retry.
  - [x] `01.6.10` — Documentation & Acceptance: [исследование](docs/research/03-reliability/README.ru.md), [воспроизведение](docs/research/03-reliability/reproduction.ru.md), [evidence](docs/research/03-reliability/evidence/manifest.json), [шпаргалка](docs/cheatsheets/reliability-cheatsheet.ru.md) EN/RU; финальные локальные тесты прошли, PR #14 merged, Issue #13 closed.
- [x] `01.7` — Baseline Benchmark ([Issue #15](https://github.com/LetovS/dotnet-agentic-ai-lab/issues/15)): исследование проверено офлайн; финальная интеграционная/PR-приёмка ещё не подтверждена.
  - [x] `01.7.1` — Benchmark Design & Environment: [дизайн](docs/research/04-baseline-benchmark/design.ru.md), закреплённые профили и ожидания.
  - [x] `01.7.2` — Native Ollama Metrics: пять проб, CPU-only guard.
  - [x] `01.7.3` — Native Benchmark Harness: Smoke/Pilot, проверка версии, Compatibility Smoke.
  - [x] `01.7.4` — Cold / Warm / Repeated Prompt: 30 измерений сопоставленных задач.
  - [x] `01.7.5` — Model & Thinking Comparison: 15 дополнительных измерений, бюджеты 256/1024, отдельный учёт отсутствия текста.
  - [x] `01.7.6` — Application Benchmark Harness: точный Replay, Deferred Capture; 46 запросов Smoke/Pilot, 10 сопоставимых пар.
  - [x] `01.7.7` — Comparative Experiments: 170 запросов, 80 измерений, 40/40 пар.
  - [x] `01.7.8` — Results & Analysis: раздельные inference/client metrics, оценка текста, 125 основных измерений.
  - [x] `01.7.9` — Documentation & Acceptance: [отчёт](docs/research/04-baseline-benchmark/README.ru.md), [воспроизведение](docs/research/04-baseline-benchmark/reproduction.ru.md), архивы и офлайн-анализ проверены; до закрытия Issue #15 обязательны локальные build/tests, CI и merge.

Соглашение по тестовым данным: до пяти простых коротких сценариев оставляем в `InlineData`; объёмные и сложные сценарии выносим в типизированные `TheoryData`/`ClassData` в `TestData` соответствующей функциональности. При необходимости используем `MemberData`.

**Далее — подтвердить финальную приёмку 01.7.** Миграция на .NET 10 LTS — отдельная задача P0; не смешиваем изменения runtime с историческим baseline. Затем Stage 02. Факультатив: [LLM Internals / Mental Models](docs/research/01-generation-options/mental-models.ru.md).

Подробные критерии и дальнейшие этапы находятся в [ROADMAP.md](ROADMAP.md).

## Ретроспектива после 01.7

Семь этапов LLM Fundamentals сформировали границу между приложением и моделью до перехода к агентам. Генерация рассматривается как внешняя операция с типизированным контрактом, Cancellation, валидацией и явной семантикой отказов. Автономные агенты, инструменты, persistent sessions, RAG, KAG и готовый к эксплуатации Service Desk ещё не реализованы.

| Этап | Инженерный результат / ментальная модель |
|---|---|
| 01.1 | Абстракция провайдера и валидация конфигурации. Доступность транспорта и модели не равна корректности приложения. |
| 01.2 | Явные HTTP/Application контракты и детерминированные тесты, независимые от качества inference. |
| 01.3 | Семантический порядок сообщений и stateless context. Роли, переданные клиентом, не являются авторизацией. |
| 01.4 | Sampling controls и размер контекста — разные вещи; предыдущий prompt/cache state может влиять на ответ даже с фиксированным seed. HTTP-успех не равен качеству. |
| 01.5 | Streaming улучшает воспринимаемую отзывчивость в измеренных условиях. TTFC не равен TTFT, SSE chunk не равен токену. |
| 01.6 | Deadline владеет бюджетом Retry; Cancellation должен достигать потребителя ресурса; транспортный успех не равен семантическому; Fault Injection подтверждает контракты и Recovery. |
| 01.7 | Residency, KV Cache, бюджет и выбор модели доминируют в локальной последовательной серии; Replay и Residual Delta разделяют inference и доставку; качество проверяется отдельно. |
| DEV-01 | Воспроизводимый Issue-to-merge workflow на PowerShell, явный staging, локальные и CI gates. |

За Reliability количество тестов выросло с 183 до 345 (+162, +88,5%). Из 49 успешных экспериментальных проверок 29 выполнены в окружении реальной Ollama, 20 — с Controlled HTTP Fake; негативные случаи считаются пройденными при ожидаемом отказе. В четырёх заключительных отчётах напрямую зафиксировано 20 upstream-запросов на 14 API-запросов. Это доказательство поведения в проверенных условиях, не Production throughput или Availability. См. [исследование](docs/research/03-reliability/README.ru.md).

### Открытый технический долг и границы

Это кандидаты дальнейшей работы, связанные с существующими областями Roadmap, а не новые принятые задачи или автоматически созданные Issues.

| Приоритет / область | Оставшиеся задачи |
|---|---|
| P0 / 00.5 | Переход всех проектов на .NET 10 LTS; проверка зависимостей, IDE, CI, Swagger и тестов. Не позиционировать неподдерживаемый baseline как production-ready. |
| 00.4 | Явная проверка удалённых branch protection, required checks и metadata: наличие скриптов и успешного PR не доказывает все настройки. |
| 09.2 | Расширить завершённый последовательный baseline 01.7: конкурентная нагрузка, ресурсная телеметрия, больше задач и моделей. |
| 09.1 / 09.4 | Structured Logging, корреляция traces/metrics и безопасные диагностические данные. Ожидаемые отказы пока порождают error-логи .NET 9 exception middleware; безопасность публичного ответа не равна безопасности серверных логов. |
| 09.4 / 09.5 | Ограничить размер error body и потребление ресурсов; проверить trust boundaries, concurrency, admission control и backpressure. |
| 09.6 | Оценить Circuit Breaker, Bulkhead, Retry-After, backoff/jitter и идемпотентность до обобщения текущей Retry Policy прямой Ollama. |
| 09.7 | Убрать или контролировать регрессом зависимость фильтра incomplete response от текста исключения OllamaSharp; проверить предупреждения анализатора Cancellation cleanup и архитектурные ограничения. |
| 02 / 03 | Спроектировать отдельную валидацию Structured Output и Tool Calls: текущий контракт непустого текста нельзя автоматически применять к tool-only ответам. |

### Целостность evidence и воспроизводимость

Исходные отчёты не пересериализуем и не перезаписываем. SHA256 манифеста Reliability рассчитаны по первоначальным байтам. При ревью репозитория обнаружено, что правило `*.json text eol=lf` преобразовало все 14 исходных CRLF-отчётов. Оригиналы восстановлены побайтно; локальный `.gitattributes` в evidence отключает нормализацию только для `reliability-*.json`. Исходный манифест не изменён. Проверены и PowerShell harnesses: после приведения CRLF к LF хеши текущего Streaming, финального Reliability и Cancellation скриптов совпадают с историческими. В новых отчётах сохраняем фактический хеш выполненного скрипта; эквивалентность после нормализации не означает идентичность байтов или сохранность ранних версий harness.

### Результаты Benchmark и дальнейшая работа

[Итог 01.7](docs/research/04-baseline-benchmark/README.ru.md): офлайн-анализ проверяет 2904 файла внутри архивов и 970 исходных SHA256 основных запросов/ответов. 40/40 прикладных пар сопоставимы; средний Residual Delta +1,293 мс Buffered / +0,477 мс Streaming. Это локальные последовательные тайминги, не CPU-time или SLA. Семь Thinking-ответов без текста; малая модель стабильно ошибается в задаче на контекст. Следующие учебные цели — Structured Output, детерминированные tools и Evaluation; Model Routing и конкурентная нагрузка остаются дальнейшей работой.

## GitHub workflow

1. `ROADMAP.md` определяет, что предстоит сделать.
2. GitHub Issue фиксирует конкретную работу и критерии приёмки.
3. Feature branch создаём из Issue (через GitHub или `gh issue develop <issue> --base develop --name <branch> --checkout`); она содержит реализацию.
4. Pull Request связывает код с Issue, запускает CI и проходит проверку.
5. После merge в `develop` Issue закрывается вручную: GitHub не выполняет auto-close по `Closes #...` для PR, направленных не в default branch.
6. Релизная ветка `develop` вливается в `main` отдельным PR.

Подробные правила коммитов, веток, тестов AAA и секретов находятся в [CONTRIBUTING.md](CONTRIBUTING.md). Автоматизированный вариант — [PowerShell workflow DEV-01](scripts/github/README.ru.md).
