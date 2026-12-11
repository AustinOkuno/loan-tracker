# CLAUDE.md

Guidance for AI agents (and humans) working in this repository. Read this, then `docs/LESSONS.md`,
then `docs/ROADMAP.md` before starting any task.

## What this is
A C#/.NET 10 + React/TypeScript loan insurance tracker: ingests lender loan files (CSV/JSON/XML),
validates and maps them into PostgreSQL, flags loans with lapsed/expiring/insufficient insurance, and
shows them on a dashboard. Architecture: `docs/ARCHITECTURE.md`. API contract: `docs/API.md`. File
formats and validation rules: `docs/DATA_FORMATS.md`.

## Commands
```bash
dotnet build                                   # warnings are errors
dotnet test tests/LoanTracker.UnitTests        # fast, no I/O
dotnet test tests/LoanTracker.IntegrationTests # needs Docker (Testcontainers PostgreSQL)
dotnet format --verify-no-changes              # CI enforces formatting
cd web && npm ci && npm run lint && npm run typecheck && npm test && npm run build
```

## Rules
- **Contracts first.** `docs/API.md` and `docs/DATA_FORMATS.md` are the source of truth. If you change
  behavior, change the doc in the same PR.
- **Domain stays pure.** No EF, I/O, or `DateTime.Now` in `LoanTracker.Domain`. Use `TimeProvider` in
  other layers; never call `DateTime.Now`/`UtcNow` directly.
- **Ingestion streams.** Never read a whole file into memory; yield records.
- **Every rule has a test.** New validation rule → unit test with a minimal failing record. New endpoint
  → integration test. Bug fix → regression test first.
- **Packages:** versions only in `Directory.Packages.props`.
- **Small PRs.** One milestone slice per PR, CI green before merge, squash merge.
- **Fictional data only.** No real bank names or real personal data in samples or seeds.

## Recursive improvement loop
At the end of each work session (or PR):
1. Append any mistake, surprise, or wall you hit to `docs/LESSONS.md` (what happened, the fix, how to avoid).
2. Update `docs/ROADMAP.md` statuses.
3. If you repeated the same multi-step procedure twice, write it down under "Procedures" below.

## Procedures
### Run parallel work streams
1. Land shared contracts first (interfaces, `docs/API.md`, `docs/DATA_FORMATS.md`) and pre-create projects in the `.sln`.
2. One `git worktree add /home/user/wt/<name> -b feat/<name> origin/main` per stream; give each agent its absolute path,
   the files it owns, and the files it must not touch.
3. Only the coordinating session edits the milestone table in `docs/ROADMAP.md`; agents may edit only their own row.
4. Merge one PR at a time; after each merge, merge `main` into the next branch, union-resolve `docs/LESSONS.md`,
   re-run checks, push, open the PR, wait for green, squash-merge.
5. Before merging a backend and frontend that were built against mocks, run them together against real data
   (generated files through the real API) and look at the UI; mocks hide contract drift.

### Ship a PR
1. Branch from latest `main` (`feat/…`, `fix/…`, `chore/…`, `docs/…`).
2. `dotnet build && dotnet test` (and web checks if `web/` changed) locally.
3. Push, open PR with summary + test evidence, wait for CI, squash-merge when green, delete branch.
4. Rebase any other open branches on the new `main`.
