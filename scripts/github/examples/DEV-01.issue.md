## Objective

Remove repetitive manual Git and GitHub CLI orchestration while keeping human control of commits and merges.

## Scope

- [ ] Create or resume an issue and its linked work branch from develop.
- [ ] Generate valid Conventional Commit titles and issue/roadmap footers.
- [ ] Push work and create or update a Draft PR targeting develop.
- [ ] Run Release restore, build and test; make the PR ready and verify CI.
- [ ] Squash merge only on explicit confirmation, close the issue after verified merge, and synchronize develop.
- [ ] Document safe retry, dry-run, and bootstrap usage in English and Russian.

## Acceptance criteria

- [ ] Local PowerShell parser and contract checks pass.
- [ ] Dry-run does not create an issue or branch.
- [ ] Real issue metadata and linked work branch are correct.
- [ ] Commit references use the actual issue number and DEV-01.
- [ ] Draft PR is created after the first commit; repeated publish reuses it.
- [ ] Complete without -Merge makes the PR ready without merging.
- [ ] After CI passes and merge is confirmed, the PR is merged into develop, the issue is closed, and local develop is synchronized.

## Verification

Run Test-RepositoryWorkflow.ps1 and execute the bootstrap workflow in this issue itself.
No changes to the application or CI workflow are in scope.
