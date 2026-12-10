# Lessons learned

A running log of mistakes, walls, and patterns discovered while building this repo. The agent reads
this before each work session and appends to it after. Newest first within each section.

## Environment and tooling
- **Sandbox cannot reach `dot.net`/`builds.dotnet.microsoft.com`** (proxy 403). Install the SDK from
  Ubuntu's archive instead: `apt-get install dotnet-sdk-10.0` (Ubuntu 24.04 ships .NET 8 and 10).
  GitHub Actions runners can use `actions/setup-dotnet` normally.
- **Docker daemon is not running by default** in the sandbox: start it with `dockerd &` before
  Testcontainers tests. Local PostgreSQL 16 binaries also exist at `/usr/lib/postgresql/16/bin`.
- **First push to an empty repo** prints `push negotiation failed`; it still succeeds. Verify with
  `git ls-remote origin`.

## .NET
- **C# params collections + `[]`:** `Csv(params T[][] rows)` called as `Csv([])` binds `[]` to the
  *outer* array (zero rows), not one row with no overrides. Use a named empty `T[]` for that case.
- **Async `XmlReader` is ~2x slower** than sync (`XNode.ReadFromAsync` per record: ~25k vs ~50k
  records/s). Kept async because Kestrel request streams forbid sync I/O; revisit if XML is a bottleneck.
- **`Utf8JsonReader` streaming:** to read a huge array without `JsonDocument.Parse` on the whole file,
  keep a refillable buffer + `JsonReaderState`, and use `JsonDocument.TryParseValue` per element; on
  `false` rewind to a copied reader checkpoint and refill. Grow the buffer when one record fills it.
- **Testing "flat memory":** feed parsers a lazily generated `Stream` (never a `MemoryStream` of the
  whole file) and compare `GC.GetTotalMemory(true)` early vs. at the end; log throughput via
  `ITestOutputHelper` instead of asserting timings.
- `TreatWarningsAsErrors` + `AnalysisLevel=latest-recommended` flags underscores in xUnit test names
  (CA1707). Suppressed for `tests/**` in `.editorconfig` instead of renaming tests.
- `InvariantGlobalization=true` makes `{x:C0}` render `¤`. Format money as `${x:N0}`.
- Central Package Management (`Directory.Packages.props`): never put `Version=` on a `PackageReference`;
  add the version centrally. Prevents parallel branches from drifting package versions.

## Process
- **Agents get cut off mid-task.** M1 was resumed from an uncommitted worktree after a usage limit.
  Commit each slice (code, then each test file) as soon as it builds, so work survives interruption.
- Parallel work streams only stay conflict-free if shared contracts land first. M0 ships the
  ingestion interfaces, `docs/API.md`, and `docs/DATA_FORMATS.md` before any implementation starts.
- Pre-create every project in the `.sln` in the scaffold PR so feature branches never edit the `.sln`.

## CI (GitHub Actions)
- `hashFiles()` is **not available in a job-level `if:`**. Using it there makes the whole workflow
  invalid: the run shows "failure" with zero jobs and no log. Detect optional parts in a step and gate
  later steps on its output instead. After pushing a workflow change, always confirm jobs actually
  started (`gh api repos/{o}/{r}/actions/runs/{id}/jobs`).
- Subagents can't use `isolation: worktree` in this environment; create `git worktree add` dirs
  manually under `/home/user/wt/<name>` and give each agent its absolute path.
- Background subagents die mid-task when the plan's usage window runs out. Their uncommitted work stays
  in the worktree; resume by inspecting `git status` there rather than starting over.
