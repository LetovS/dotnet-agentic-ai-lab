## Summary

Introduce small PowerShell wrappers for the repository delivery workflow:
issue and linked branch creation, staged commits, Draft PR publication,
Release validation, Ready for Review, CI checks and confirmed squash merge.

## Design decisions

- Reuse the existing GitHub metadata bootstrap and current CI conventions.
- Derive issue numbers from work branches and roadmap IDs from issue titles.
- Preserve the human decision to stage changes and approve a merge.
- Stop on nonzero native command exit codes; allow deliberate retry after partial success.
- Do not use force-push, admin bypass or automatic merge.

## Verification plan

- Local PowerShell parser and contract smoke test.
- Read-only WhatIf preview.
- Real linked issue and branch, Draft PR, repeat publish, Ready for Review.
- Existing Release build/tests and both CI checks.
- Confirmed squash merge, issue closure and develop synchronization.

## Limitations

The wrappers are designed for one work branch and one PR per stage in this repository.
They do not synchronize GitHub Projects or implement concurrent workflow locking.
