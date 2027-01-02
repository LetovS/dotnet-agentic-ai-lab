# Воспроизведение и приёмка

[English version](reproduction.md) · [Итоговый отчёт](README.ru.md)

## Офлайн-проверка (обязательная для приёмки документации)

Из корня репозитория, Python 3.10+:

```powershell
python .\docs\research\04-baseline-benchmark\analyze.py
```

Ожидаем `PASS: 2904 archive members verified; 60 native requests (45 measured); 170 application requests (80 measured), 40 comparable pairs; 970 primary entity hashes.` Скрипт читает ZIP без распаковки, проверяет SHA256 архивов и каждого файла, исходные хеши из отчётов, формы основных запросов, runtime snapshots, протоколы Native и SSE/JSON, кешированные токены, порядок пар, декодированный текст и арифметику таймингов. Четыре подготовительных отчёта проверяются по целостности и не включаются в основную статистику. Параметр `--output <каталог>` позволяет сохранить вычисленные файлы в другом месте. Анализ намеренно привязан к этой исторической выборке, не является универсальным ingestion для новых запусков. Ручные оценки версионируются отдельно, их метки не выдаются за автоматически измеренные метрики.

## Live Native (необязательно, новые независимые данные)

Использовать ревизию исходников из отчёта, PowerShell 7.4+, закреплённые model digest, Ollama 0.40.26, loopback, отсутствие других потребителей Ollama. См. [Native Harness](native-harness.ru.md). Историческое значение ExpectedServerVersion по умолчанию — 0.40.3, поэтому обязательно указать 0.40.26. Не менять версию незаметно. Сначала Smoke; после каждого запуска проверить пустой `ollama ps`. Фиксировать окружение и сохранять частичные отказы. Из чистого рабочего дерева:

```powershell
$common = @{
    ExpectedServerVersion = '0.40.26'
    Phase = 'Measurement'
    Mode = 'Streaming'
    PromptSet = 'Mixed'
    Repetitions = 5
}
# EXP-01..03 (10, 12, 20 записей)
foreach ($condition in @('Cold', 'WarmVaried', 'Repeated')) {
    .\tests\experiments\Measure-OllamaBenchmark.ps1 @common `
        -Profiles P01,P02 -Condition $condition -MaxOutputTokens 256
}
# EXP-04 (6 записей)
.\tests\experiments\Measure-OllamaBenchmark.ps1 @common `
    -Profiles P03 -Condition WarmVaried -MaxOutputTokens 256
# EXP-05 (12 записей)
.\tests\experiments\Measure-OllamaBenchmark.ps1 @common `
    -Profiles P02,P03 -Condition WarmVaried -MaxOutputTokens 1024
```

## Live Application (необязательно)

См. [Application Harness](application-harness.ru.md): три терминала Release, корректный синтаксис переменных окружения PowerShell, чистый relay, перезапуск процессов, CPU-only capture, отключение Retry, health checks. Ollama 0.40.26, P01, указанная ревизия приложения. При изменении окружения сначала Smoke и Pilot. Основная серия:

```powershell
.\tests\experiments\Measure-ApplicationBenchmark.ps1 `
    -ExpectedServerVersion '0.40.26' -Phase Measurement `
    -Modes Buffered,Streaming -PromptCount 5 -PairsPerPrompt 4
```

170 запросов, 80 измерений, 40 завершённых пар, без run/cleanup errors. Несопоставимые пары фиксировать как есть. Не заменять историческую выборку ради совпадения цифр. Даже при одинаковом seed новые измерения могут отличаться. Relay — экспериментальный инструмент, только loopback.

## Структура evidence

| Файл | Назначение |
|---|---|
| `native-main.zip` | Оригинальный переданный ZIP, 5 отчётов, 60 samples (365 файлов) |
| `application-main.zip` | Основной RAR переупакован без изменения содержимого файлов (1956) |
| `application-calibration.zip` | Оригинальный ZIP калибровки (33 файла) |
| `application-smoke.zip` | 115 захваченных файлов + исходный отчёт |
| `application-pilot.zip` | Переупакованный Pilot RAR (415 файлов) |
| `native-smoke.zip` | 18 захваченных файлов + исходный отчёт |
| `native-pilot-*.json`, `native-compatibility-smoke.json` | 4 исходных подготовительных отчёта, raw samples не предоставлены |
| `probes/manifest.json` | Отдельный, ранее подготовленный exploratory dataset |

Всё новое evidence перечислено в `evidence/manifest.json`, ранее подготовленные probes остаются в своём манифесте. Не изменять исходные байты; локальный `.gitattributes` отключает нормализацию. Данные синтетические, но содержат локальные пути и сведения о машине. Проверить перед публичным размещением, не редактировать оригиналы на месте. Отказ из-за дрейфа версии и stale build Relay — документированные наблюдения, не пропущенные основные измерения.

## Финальная приёмка репозитория

Применить только новые/изменённые файлы. Проверить `git status`, выполнить офлайн-анализ, сравнить вычисленные результаты, собрать и протестировать Release (проект Relay при необходимости отдельно). Коммит `docs(evaluation): document baseline benchmark results`, шаг `01.7.9` / `Refs #15`. Создать draft PR с допустимым Conventional Commit заголовком `test(evaluation): benchmark native and application llm paths`, проверить локальные/CI gates, провести ревью, squash merge в develop и закрыть Issue #15 только после фактического merge. См. [workflow](../../../scripts/github/README.ru.md). 345 тестов — последняя подтверждённая контрольная точка 01.6, не новый запуск здесь. .NET 10 LTS migration остаётся P0. Фактический удалённый статус PR/Issue не заявляется.
