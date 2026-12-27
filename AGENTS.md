# AGENTS

This repository is a `.NET 10` backend template (DDD + vertical slices: `Domain`, `Application`,
`Infrastructure`, `WebAPI`, `Consumer`, `Jobs`, `Contracts`, `DatabaseMigrator`). Durable architecture,
testing, convention, infrastructure, workflow and domain knowledge lives in a small OKF knowledge base
at `.okf/knowledge/` (~22 concepts) — this file is a router into it, not the knowledge base itself.

## Before non-trivial repository work

1. Identify the paths you're likely to touch.
2. Query OKF for relevant knowledge before broad exploration — via the `okf` MCP server
   (`okf_load_bundle` on `.okf/knowledge` once per session, then `okf_query`/`okf_search` with a short
   query for the feature/domain/technology involved), or `okf search -q "<topic>"` / `okf show -detail`
   on the CLI.
3. Retrieve and follow applicable `governance: constraint` concepts; read `governance: context`
   concepts only when you need the "why."
4. **Do not enumerate, read, or inject the complete `.okf/knowledge` bundle into context for normal
   tasks.** A handful of targeted concepts per task is normal; the whole bundle is not.
5. Inspect the actual source code at the relevant paths — source code is authoritative when it
   conflicts with a concept.
6. Implement, then verify (see below).
7. **Mandatory, every time code under `src/`, `tests/`, or the build/PR/verification workflow
   changes:** check OKF for a concept covering what you changed, and update it (or create one) if
   anything in it is now stale, incomplete, or missing — see
   `.okf/knowledge/workflows/okf-maintenance.md`. This is part of "done," not optional cleanup. It's
   fine to conclude no edit is needed, but only after checking — don't skip the check because the
   change looks small.

`docs/` is human-facing documentation. Do not use it as routine agent context, and never source new
OKF concepts from it — only read/edit it when a task explicitly asks for documentation work or points
you at a specific document.

## Testing and verification

During implementation, use `scripts/test-local.ps1` to run the smallest relevant project or filtered
test scope. Before completion, run `.\scripts\test-local.ps1 -Mode Verify`; it formats, builds with two
MSBuild workers, then runs every test project sequentially. Never overlap build/test phases or start
multiple full-suite runs. Targeted testing supplements, but does not replace, final full verification.

## Git output

- Commit messages must use Conventional Commit format.
- Keep the commit subject concise.
- Add at most one short explanatory body sentence when the subject alone is insufficient.
- For pull-request work, retrieve the applicable OKF workflow before drafting.

## Always

- Never commit or print secrets, credentials, connection strings, or API keys.
- Production hosts consume only service-isolated files at `/run/secrets/app`; query the OKF production
  configuration concept before changing host startup, runtime secrets, JWT defaults, or production Compose.
  Never reintroduce a default/checked-in production JWT key, runtime secret env vars, or Doppler in the apps.
- Keep one top-level class, record, struct, interface, or enum per source file. Additional types are
  allowed only when they are nested inside their containing type.
- CI/CD automation is owned by `devops-toolkit`; this repo holds only thin, immutable-release-pinned callers and
  application configuration. Query the OKF `ci-cd` concept before changing `.github/`, Dockerfiles, or
  deployment files, and never put secrets in workflow inputs, Docker build args, or config files.
- Keep this file small — durable rules and explanations belong in `.okf/knowledge/`, not here.
