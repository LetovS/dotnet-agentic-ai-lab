# Repository workflow automation (DEV-01)

[Russian version](README.ru.md)

Small PowerShell 7.4+ wrappers for the existing Git/GitHub CLI/.NET development workflow. Run all commands from the repository root in an authenticated `pwsh` session. Use an `origin` remote on github.com with identical fetch/push repository. `develop` remains the integration branch; `main` remains stable/default. The existing `Initialize-GitHubMetadata.ps1` is unchanged. Initialize labels and milestones first if necessary.

| Script | Responsibility |
| --- | --- |
| `Start-RoadmapStage.ps1` | Find or create an issue with agreed metadata, sync develop, create or resume its linked work branch. |
| `New-StageCommit.ps1` | Commit only staged changes with validated type/scope and generated issue/roadmap footer. |
| `Publish-RoadmapStage.ps1` | Push without force; create Draft PR after the first actual file change, or reuse the existing PR. Optional `-BodyFile` updates its body explicitly. |
| `Complete-RoadmapStage.ps1` | Restore/build/test Release, push, mark Ready for Review and check CI. `-Merge` requests an explicit squash merge confirmation. |
| `Get-RoadmapStageStatus.ps1` | Read issue/PR state and links; `-IssueNumber` works from develop. |
| `Test-RepositoryWorkflow.ps1` | Local parser and pure contract tests, including native failure handling. |

## Example: roadmap stage

```powershell
.\scripts\github\Start-RoadmapStage.ps1 `
    -Roadmap '01.6' -Title 'Implement LLM reliability' `
    -Slug 'reliability' -Area 'llm' `
    -Milestone 'v0.1.0 - LLM Foundations' -WhatIf
# Repeat without -WhatIf when the plan is correct.
```

Pass `-BodyFile` with the actual objective, scope, acceptance and verification plan. Existing stages must use the same title, type, slug and metadata on retry. Do not start a parallel workflow for the same issue. Numeric stage IDs and technical iteration IDs such as `DEV-01` are supported. Issue labels follow the existing metadata script; `area: infrastructure` and Conventional Commit scope `repo` are different taxonomies.

```powershell
# Stage deliberately chosen changes, in Visual Studio or with git add <paths>.
.\scripts\github\New-StageCommit.ps1 `
    -Type feat -Scope llm -Message 'implement provider timeout' -Step '01.6.1'

.\scripts\github\Publish-RoadmapStage.ps1 `
    -Title 'feat(llm): improve provider reliability'

# Further changes and commits, then republish without creating another PR.
.\scripts\github\Publish-RoadmapStage.ps1
.\scripts\github\Get-RoadmapStageStatus.ps1

# Ready for Review, not merge:
.\scripts\github\Complete-RoadmapStage.ps1

# Explicit merge after review:
.\scripts\github\Complete-RoadmapStage.ps1 -Merge
```

Every commit records `Refs #<actual issue>` and `Roadmap: <stage or substep>`. The squash title includes `(#<actual PR>)`, with the root stage in the footer. The complete script requires the two existing CI jobs (`Build and Test` and `Validate Conventional Commit title`) to pass. Other checks must pass or be skipped; branch protection still applies. `-Merge` reruns validation and prompts for `MERGE #<actual PR>`. The checked head SHA is passed to the merge command.

## First installation / self-test

Extract the package **outside the repository**. From the clean, synchronized local develop branch, run `Test-RepositoryWorkflow.ps1` from that temporary directory and then `Start-RoadmapStage.ps1` from the extracted copy with `-Roadmap DEV-01 -Title 'Automate repository workflow' -Slug 'repository-workflow' -Type chore -Area infrastructure -Milestone 'v0.1.0 - LLM Foundations' -BodyFile <extracted examples/DEV-01.issue.md>`. Preview with `-WhatIf` first. Once the linked branch is checked out, copy the new files into `scripts/github/`, preserving the existing initializer. Stage, commit with `chore(repo): automate repository workflow` and `-Step DEV-01`, publish a Draft PR using `examples/DEV-01.pr.md`, repeat publish and verify status. Complete without `-Merge` first, then merge if desired. See the Russian version for exact bootstrap commands.

## Safety and recovery

- `-WhatIf` on the four modifying scripts allows read-only inspection; no git fetch/push, issue/PR write, file copy, build or test is executed after the preview. It is not a full remote permission or policy simulation.
- Never force-push, reset, auto-stage, bypass branch protection or auto-merge. The `New-StageCommit` script needs network access to verify the issue and step. All other modifying operations require a clean tree.
- If a native command fails, the script stops. Earlier successful operations are not rolled back; inspect state and retry. Issue discovery uses paginated repository issues; PR discovery is capped at 1000 and refuses ambiguity. Duplicate prevention assumes sequential runs, not concurrent writers.
- If CI checks have not appeared yet, wait for the real GitHub checks to start and rerun Complete. Do not bypass missing checks. The command can be interrupted with Ctrl+C; inspect the PR before retrying.
- If the merge succeeded but issue closure or local sync failed, run `Complete-RoadmapStage.ps1 -IssueNumber <actual number>` from develop (or from the original work branch). The script checks actual MERGED state and does not create a second PR or merge a second time. Local branch cleanup can be finished manually if GitHub CLI did not remove it. No branch is forcibly deleted by our own scripts.
- If there is a merge conflict, manually resolve it on the feature branch, commit and republish. If develop diverges, reconcile manually; there is no reset.
- Tests and manual acceptance, secrets review and documentation are still the developer's responsibility. The wrappers do not mark unchecked PR checkboxes as completed or modify the issue body on retry.
