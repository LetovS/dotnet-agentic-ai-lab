# Evidence / Данные исследования

[English report](../README.md) · [Русский отчёт](../README.ru.md)

| File | Provenance / Происхождение |
|---|---|
| [temperature/initial-observations.json](temperature/initial-observations.json) | Summary from earlier session observations, not the original raw file / Сводка начальной и повторной серий, не исходный лог |
| [temperature/transcribed-k6.jsonl](temperature/transcribed-k6.jsonl) | EXP-01e console transcription / Транскрипция консоли |
| [top-k/transcribed-k6.jsonl](top-k/transcribed-k6.jsonl) | EXP-02 console transcription / Транскрипция консоли |
| [top-p/transcribed-k6.jsonl](top-p/transcribed-k6.jsonl) | EXP-03 console transcription / Транскрипция консоли |
| [seed/transcribed-k6.jsonl](seed/transcribed-k6.jsonl) | EXP-04 console transcription / Транскрипция консоли |
| [max-output-tokens/transcribed-k6.jsonl](max-output-tokens/transcribed-k6.jsonl) | EXP-05 console transcription / Транскрипция консоли |
| [kv-cache/native-greedy.json](kv-cache/native-greedy.json) | Original diagnostic JSON / Исходный отчёт |
| [kv-cache/application-greedy.json](kv-cache/application-greedy.json) | Original diagnostic JSON / Исходный отчёт |
| [kv-cache/prompt-cache.json](kv-cache/prompt-cache.json) | Original diagnostic JSON / Исходный отчёт |
| [evaluation.csv](evaluation.csv) | Derived per-run evaluation and UTF-8 SHA256 / Расчётная оценка и SHA256 |

The diagnostic files preserve the original bytes (including encoding). All 14 recorded response hashes were independently recalculated from UTF-8 text and matched. The five transcriptions preserve reported metadata and values, including 30 full measured responses; recorded UTF-16 lengths were checked for all 30. JSON formatting is normalized and the transcriptions are not original export files. Initial observations retain only data available in the session summary; missing raw texts are not fabricated. `evaluation.csv` does not score the technical prompt using the creative-task criteria. All data are synthetic educational prompts/responses; review for sensitive data before public release. The original local k6 logs should be preserved separately and, if committed, clearly labeled as originals. There are no Qwen3.5 measurements yet.

В диагностических файлах сохранены исходные байты, включая кодировку. Все 14 SHA256 пересчитаны по UTF-8 тексту и совпали. Пять транскрипций сохраняют сообщённые метаданные, значения и 30 полных измеренных ответов; для всех 30 проверена длина UTF-16. Формат JSON нормализован, это не исходные файлы экспорта. Начальные наблюдения содержат только доступную сводку; недостающие тексты не реконструировались. Технический prompt не оценивается по критериям творческой задачи в `evaluation.csv`. Данные представляют учебные запросы и ответы; перед открытой публикацией проверить отсутствие чувствительных сведений. Оригинальные локальные логи k6 сохранить отдельно и, если добавлять в Git, явно маркировать как оригиналы. Замеров Qwen3.5 пока нет.
