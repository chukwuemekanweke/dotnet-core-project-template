# Template repository workflow

The following scripts and account setup belong to the source template repository. Generated projects omit this automation.

The Windows PowerShell workflow command automates branch creation, validation,
AI-assisted commit and pull-request drafting, publishing, and returning to an
updated `main` after merge. It requires Git, GitHub CLI (`gh`), the .NET 10 SDK,
and an installed and authenticated Codex CLI. On Windows, the workflow selects a
Codex executable that has its matching sandbox helper, including the version
bundled with the Codex VS Code extension.

This repository publishes through the `chukwuemekanweke` GitHub account without
switching the globally active `gh` login. Git pushes use the
`github-chukwuemekanweke` SSH host alias. Pull-request commands read the
account-specific token from an encrypted local credential and verify the account
before doing any remote work.

Configure the SSH alias in `%USERPROFILE%\.ssh\config`:

```sshconfig
Host github-chukwuemekanweke
    HostName github.com
    User git
    IdentityFile ~/.ssh/id_ed25519_chukwuemekanweke
    IdentitiesOnly yes
```

Configure this clone to use that alias if its `origin` still uses HTTPS:

```powershell
git remote set-url origin git@github-chukwuemekanweke:chukwuemekanweke/dotnet-core-project-template.git
```

Save the PAT once after cloning the repository:

```powershell
.\scripts\git-workflow.ps1 setup-auth
```

Use a PAT that can manage this repository. The command validates the account
before saving the credential under
`%LOCALAPPDATA%\BackendProjectTemplate`. Windows encrypts the token for the
current user on the current computer, so it is loaded automatically on later
workflow runs. During publishing, the workflow also exposes that credential as
`GITHUB_USERNAME` and `GITHUB_PAT` for authenticated package access.
`CHUKWUEMEKANWEKE_GITHUB_TOKEN` remains available as a temporary override for the
current shell. Do not add the private key, token, or encrypted credential file to
this repository.

Start a feature branch from the latest `origin/main`:

```powershell
.\scripts\git-workflow.ps1 start -Epic 12 -Feature 34 -Label "user-profile"
```

This creates a branch named `epic-12/be-34-user-profile`. For work without an
epic or user story, provide only a branch name:

```powershell
.\scripts\git-workflow.ps1 start my-branch
# Equivalent named option:
.\scripts\git-workflow.ps1 start -BranchName "my-branch"
```

Standalone names are normalized under `feature/cn/`: `my-branch` and
`feature/my-branch` become `feature/cn/my-branch`, while
`feature/cn/my-branch` remains unchanged.

After making changes, stage only the intended files and publish them:

```powershell
git add src tests
git diff --cached
.\scripts\git-workflow.ps1 publish
```

`publish` invokes `scripts/test-local.ps1 -Mode Verify` for the formatting check, build and sequential tests.
Run `dotnet restore` separately after dependency changes. Codex inspects a
disposable Git worktree containing the branch history and staged diff, and
drafts a Conventional Commit message, PR title, and completed
`.github/pull_request_template.md`. The temporary worktree is removed before the
command pauses for approval of the commit message and again for editing or
approval of the PR. PRs are drafts by default; pass `-Ready` to create a
ready-for-review PR, or `-SkipChecks` only when the checks have already been run
separately. If a push or PR creation is interrupted, run `publish` again; with
no staged changes, it resumes PR creation from the commits already on the
feature branch.

Once GitHub reports the current branch's PR as merged, update `main` with:

```powershell
.\scripts\git-workflow.ps1 finish
```

The local feature branch is deliberately preserved. Use `status` for Git and PR
status, or `check` to run the repository validation suite without publishing.

[Documentation index](../README.md#documentation)
