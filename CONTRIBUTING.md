# Contributing and Development Workflow

This document defines the issue, branch, commit, and Pull Request workflow for Agentic AI Lab.

## 1. Work tracking

- `ROADMAP.md` defines stages and stable task IDs such as `01.1`.
- GitHub Issues represent actionable work. Create an Issue when a task is ready; do not pre-create the entire distant roadmap.
- Use the `Roadmap task`, `Bug report`, or `Research task` Issue form.
- Issue title format: `[01.1] Add Ollama IChatClient integration`.
- Every roadmap Issue should include its Roadmap ID, objective, scope, acceptance criteria, and test/verification plan.
- Assign one milestone, one `type:*` label, one `area:*` label, and one `priority:*` label.

## 2. Milestones and project board

Milestones group work into release-sized outcomes. Their mapping to roadmap stages is defined in `ROADMAP.md`.

After the repository has been pushed to GitHub, run the metadata bootstrap script from the repository root:

```powershell
 gh auth login
 .\scripts\github\Initialize-GitHubMetadata.ps1 -WhatIf
 .\scripts\github\Initialize-GitHubMetadata.ps1
```

The script creates or updates the agreed labels and creates missing milestones. It does not create Issues; create those from the Issue forms when a roadmap task becomes active.

A single GitHub Project board is recommended with these statuses:

1. `Backlog`
2. `Ready`
3. `In Progress`
4. `In Review`
5. `Done`

The Issue is the unit of planning; the Pull Request is the unit of delivery and review.

## 3. Branching strategy

- `main` — stable, reviewed milestones/releases.
- `develop` — integration branch for completed work.
- Work branches are created from `develop` and merged back into `develop` through Pull Requests.
- Release Pull Requests merge `develop` into `main`.

Branch naming:

```text
feat/<issue-number>-<short-description>
fix/<issue-number>-<short-description>
refactor/<issue-number>-<short-description>
test/<issue-number>-<short-description>
docs/<issue-number>-<short-description>
chore/<issue-number>-<short-description>
research/<issue-number>-<short-description>
```

Example: `feat/42-ollama-chat-endpoint`.

## 4. Conventional Commits

Commit subjects follow [Conventional Commits 1.0.0](https://www.conventionalcommits.org/en/v1.0.0/):

```text
<type>(<scope>): <description>

[optional body]

[optional footer(s)]
```

Use English for commit subjects. Keep the description concise, imperative, and without a trailing period.

### Allowed types

| Type | Use |
|---|---|
| `feat` | New functionality |
| `fix` | Bug fix |
| `refactor` | Code restructuring without behavior change |
| `perf` | Performance improvement |
| `test` | Add or change tests |
| `docs` | Documentation-only change |
| `ci` | CI workflow changes |
| `build` | Build system or dependency changes |
| `chore` | Repository maintenance and tooling |
| `revert` | Revert a previous commit |

### Scopes

Use the narrowest applicable lowercase scope:

`api`, `chat`, `ollama`, `llm`, `support`, `structured-output`, `tools`, `agents`, `workflows`, `hitl`, `rag`, `knowledge`, `evaluation`, `infra`, `tests`, `docs`, `ci`, `repo`.

Add a new scope only when a new stable area appears in the codebase.

### Linking commits to Issues and roadmap tasks

Use non-closing references in commit footers:

```text
feat(ollama): register local chat client

Refs #42
Roadmap: 01.1
```

- `Refs #42` links the commit to the GitHub Issue without closing it.
- `Roadmap: 01.1` links the change to the stable roadmap task ID.
- Do not use `Closes` in ordinary commits.

### Breaking changes

Mark a breaking change with `!` and/or a `BREAKING CHANGE:` footer:

```text
feat(api)!: change chat request contract

BREAKING CHANGE: chat requests now require a conversation identifier.
```

## 5. Pull Request rules

- PR title must follow the same Conventional Commit format as a commit subject. The `PR title` workflow validates it.
- PRs for feature work target `develop`; release PRs target `main`.
- Prefer **Squash and merge** for both feature and release PRs. In repository settings, enable squash merging and set the default squash commit message to the PR title. This makes the validated PR title the resulting integration commit message.
- Individual commits on a work branch should also follow Conventional Commits, but the current automated gate validates PR titles; per-commit `commitlint` can be added later if it becomes necessary.
- Keep PRs focused. Prefer one PR per Issue; link multiple Issues only when the change genuinely delivers them together.
- Describe what changed, why it changed, how it was verified, and any known limitations.
- The PR template is in `.github/pull_request_template.md`.

Example PR title:

```text
feat(chat): add Ollama chat endpoint
```

### Important: closing Issues when merging into `develop`

GitHub's automatic closing keywords (`Closes #42`, `Fixes #42`, etc.) only close an Issue when the PR targets the repository's default branch. Our feature PRs target `develop`, while `main` remains the default/stable branch. Therefore:

- use `Refs #42` in feature PR descriptions targeting `develop`;
- after the PR is merged into `develop`, close the Issue manually and reference the merged PR;
- use `Closes #42` only in a PR that targets the default branch and is intended to close the Issue on merge.

See [GitHub documentation on linking a PR to an Issue](https://docs.github.com/en/issues/tracking-your-work-with-issues/using-issues/linking-a-pull-request-to-an-issue).

## 6. Test conventions

All tests follow Arrange–Act–Assert (AAA):

```csharp
[Fact]
public async Task GetHealth_ReturnsOk()
{
    // Arrange
    using var factory = new WebApplicationFactory<Program>();
    using var client = factory.CreateClient();

    // Act
    var response = await client.GetAsync("/api/health");

    // Assert
    Assert.Equal(HttpStatusCode.OK, response.StatusCode);
}
```

- One test should verify one behavior.
- Keep setup, execution, and assertions visibly separate.
- Prefer deterministic tests with fake `IChatClient` implementations; tests must not require a live Ollama host unless explicitly marked as local evaluation tests.
- Name tests `Method_State_ExpectedResult`.

## 7. Coding conventions

The root `.editorconfig` is authoritative. Current agreements:

- Do not use C# primary constructors; use explicit constructors.
- Private fields use `_camelCase` and should be `readonly` when possible.
- Constants use `ALL_UPPERCASE` with underscores between words.
- Public types and members use `PascalCase`; locals and parameters use `camelCase`.
- Keep controllers thin; provider-specific details belong behind application abstractions/infrastructure.

## 8. Secrets and local configuration

- Use ASP.NET Core User Secrets for local credentials.
- Use GitHub Actions Secrets for CI credentials, only when a workflow genuinely needs them.
- Use environment variables or a dedicated secret store for deployed environments.
- `appsettings.json` may contain non-secret settings such as the local Ollama endpoint, model name, and generation defaults.
- Never commit API keys, passwords, tokens, private certificates, private datasets, or model binaries.

## 9. Definition of Done

Before requesting review:

- [ ] Scope matches the linked Issue and Roadmap ID.
- [ ] Code follows `.editorconfig` and these conventions.
- [ ] Tests follow AAA and cover the changed behavior.
- [ ] `dotnet restore` succeeds.
- [ ] `dotnet build --configuration Release` succeeds.
- [ ] `dotnet test --configuration Release` succeeds.
- [ ] No secrets or private data are included.
- [ ] Documentation and `ROADMAP.md` are updated when relevant.
- [ ] PR title follows Conventional Commits.
