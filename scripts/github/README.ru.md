# Автоматизация работы с репозиторием (DEV-01)

[English version](README.md)

Скрипты для PowerShell 7.4+, Git, авторизованного GitHub CLI и существующего .NET SDK. Запускать из корня репозитория. `origin` должен указывать на один и тот же репозиторий github.com для fetch и push. Ветка интеграции — `develop`, стабильная ветка — `main`. Существующий `Initialize-GitHubMetadata.ps1` не изменяется. Если меток или milestone нет, сначала выполните его.

## Первый запуск: проверяем DEV-01 на самой задаче

Скачайте архив `dotnet-agentic-ai-lab-dev-01.zip` в Downloads (или поправьте путь `$zip`). В PowerShell 7 из корня репозитория:

```powershell
$zip = Join-Path $HOME 'Downloads\dotnet-agentic-ai-lab-dev-01.zip'
$bootstrap = Join-Path $env:TEMP ('agentic-workflow-' + [guid]::NewGuid().ToString('N'))
Expand-Archive -LiteralPath $zip -DestinationPath $bootstrap
$tools = Join-Path $bootstrap 'scripts\github'

# Проверка синтаксиса и контрактов без изменений на GitHub.
& (Join-Path $tools 'Test-RepositoryWorkflow.ps1')

git switch develop
git pull --ff-only origin develop
git status

$stage = @{
    Roadmap = 'DEV-01'
    Title = 'Automate repository workflow'
    Slug = 'repository-workflow'
    Type = 'chore'
    Area = 'infrastructure'
    Priority = 'P1'
    Milestone = 'v0.1.0 - LLM Foundations'
    BodyFile = (Join-Path $tools 'examples\DEV-01.issue.md')
}
& (Join-Path $tools 'Start-RoadmapStage.ps1') @stage -WhatIf
& (Join-Path $tools 'Start-RoadmapStage.ps1') @stage
```

После успешного перехода в `chore/<issue>-repository-workflow` (не в develop):

```powershell
if ((git branch --show-current) -notmatch '^chore/\d+-repository-workflow$') {
    throw 'Expected DEV-01 work branch.'
}
Copy-Item -Path (Join-Path $tools '*') -Destination .\scripts\github -Recurse
# Проверьте перечень новых файлов; не добавляйте посторонние изменения.
git status --short
git add -- scripts/github
.\scripts\github\New-StageCommit.ps1 `
    -Type chore -Scope repo `
    -Message 'automate repository workflow' -Step DEV-01

.\scripts\github\Publish-RoadmapStage.ps1 `
    -Title 'chore(repo): automate repository workflow' `
    -BodyFile .\scripts\github\examples\DEV-01.pr.md
.\scripts\github\Publish-RoadmapStage.ps1
.\scripts\github\Get-RoadmapStageStatus.ps1
```

Ожидаем один Issue, связанную ветку, один Draft PR. Повторный Publish использует тот же PR. Сначала активируем PR, не вливая его:

```powershell
.\scripts\github\Complete-RoadmapStage.ps1 -WhatIf
.\scripts\github\Complete-RoadmapStage.ps1
```

Проверяем, что PR перестал быть Draft и CI успешен. После ревью:

```powershell
.\scripts\github\Complete-RoadmapStage.ps1 -Merge
```

Для merge требуется ввести `MERGE #<фактический номер PR>`; если подтверждение не совпало, PR остаётся открытым. Скрипт проверяет MERGED, только затем закрывает Issue и синхронизирует develop. Не требуется вручную угадывать номер Issue/PR. Удалять временную папку можно после проверки установки.

## Следующие этапы

Start принимает ID этапа, заголовок, slug, тип, область, приоритет, milestone и необязательный файл с описанием. Для 01.6 используйте тип `feature` (по умолчанию), область `llm` и milestone `v0.1.0 - LLM Foundations`. Идентификаторы `01.6.1` допустимы в New-StageCommit, если Issue имеет префикс `[01.6]`. Для технических задач поддерживается `DEV-01`.

Коммиты формируются из выбранных вручную staged-файлов. Scope проверяется по списку из CONTRIBUTING.md и PR title workflow. `area: infrastructure` — метка Issue, а `repo` — scope коммита: это разные списки. Publish создаёт Draft PR только после появления изменений относительно develop; в дальнейшем обычные push обновляют тот же PR. Файл описания можно передать повторно для явного обновления PR. У Complete без `-Merge` нет операции merge. С `-Merge` он повторно проверяет локальные тесты и CI, показывает итоговое сообщение squash-коммита и просит подтверждение.

## Ограничения и восстановление

`-WhatIf` разрешает read-only проверки; не выполняет изменяющие операции и не гарантирует, что запись будет разрешена GitHub. Все команды прекращают выполнение при ошибке native CLI. Уже выполненные действия не откатываются. Повторный Start с теми же параметрами находит открытый Issue и существующую связанную ветку; Publish повторно использует существующий PR. При неоднозначности или несовпадении метаданных скрипты останавливаются. Защита от дубликатов рассчитана на последовательную работу, не на конкурентные запуски.

Если CI ещё не появился, дождитесь запуска реальных проверок на GitHub и повторите Complete. Два обязательных для этой обёртки имени взяты из текущих CI workflow: `Build and Test` и `Validate Conventional Commit title`. Нет force-push, reset, auto-merge или admin bypass. Локальные проверки могут повторяться; ручная приёмка, проверка секретов и актуализация документации остаются ответственностью разработчика. Скрипт не выставляет непроверенные чекбоксы в PR.

Если merge уже произошёл, но закрытие Issue или sync не прошли, из develop запустите `Complete-RoadmapStage.ps1 -IssueNumber <фактический номер>`. Скрипт подтвердит MERGED и продолжит оставшиеся действия. При конфликте, diverged develop или неудавшемся удалении локальной ветки исправляйте состояние вручную. Не переписывайте историю develop.
