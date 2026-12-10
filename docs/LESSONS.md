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
- **`FakeTimeProvider` only moves forward** (`SetUtcNow` to an earlier time throws). A shared
  `WebApplicationFactory` that resets the clock per test must swap in a new fake behind a delegating
  `TimeProvider` (`SwitchableTimeProvider` in the integration tests) instead of rewinding.
- **Testcontainers 4.x obsoleted `new PostgreSqlBuilder()`**; pass the image to the constructor:
  `new PostgreSqlBuilder("postgres:16-alpine")`. With warnings-as-errors the old form breaks the build.
- **CA1711** rejects type names ending in `Collection`, which is the xUnit convention for
  `[CollectionDefinition]` classes. Name them `...TestGroup` instead.
- **EF Core logs `fail: Failed executing DbCommand ... __EFMigrationsHistory` on a fresh database.**
  It is the migrator probing for the history table before creating it; harmless, not a real failure.
- **`dotnet ef` needs the startup project to reference `Microsoft.EntityFrameworkCore.Design`.** Run it
  as `dotnet ef ... -p src/LoanTracker.Infrastructure -s src/LoanTracker.Api` (tool pinned in
  `.config/dotnet-tools.json`; `dotnet tool restore` first). `migrations has-pending-model-changes`
  is a quick check that the snapshot matches the model.
- **Bulk import cost is mostly index maintenance, not COPY.** Measured on 50k records through the API
  (Testcontainers, sandbox): binary COPY into the temp stage ~14%, `INSERT ... ON CONFLICT` ~65%, policy
  COPY ~20% of DB time. The two pg_trgm GIN indexes (search) alone cost ~20% of import time; keep that in
  mind before adding more indexes to `loans`. ~7k rows/sec first import, ~9k rows/sec re-import.
- **Minimal APIs honor `RequestSizeLimitAttribute`/`RequestFormLimitsAttribute` as endpoint metadata**
  (`.WithMetadata(...)`), so the 200 MB upload limit is per endpoint rather than raising Kestrel globally.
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

## Data generation
- **Exact truth needs defects that cannot cascade.** A blank/unknown loan type also removes the HELOC
  exemption (a HELOC drawn above its line would add `BALANCE_EXCEEDS_ORIGINAL`); a negative
  `OriginalBalance` also makes principal exceed it; a future origination can put maturity before it.
  The injector avoids these, and `tests/.../DataGen/ReferenceValidator.cs` (an independent mini
  implementation of DATA_FORMATS rules) checks every row. When the M1 validator lands, run the truth
  files through it too; any mismatch is a doc ambiguity to settle in DATA_FORMATS.md.
- **Policy index ambiguity in fixed-slot CSV.** `Policies[i]` could mean slot index or index among
  present policies. Policy defects only target policy i when all earlier slots are filled, so both
  readings agree.
- **Bogus global seed is shared state.** Give each `Faker` its own `Randomizer(seed)` instead of setting
  `Randomizer.Seed`, or parallel tests become nondeterministic. `string.GetHashCode` is randomized per
  process, so derive sub-seeds with a fixed hash (FNV-1a).
- **`Utf8JsonWriter` buffers until `Flush`.** Flush when `BytesPending` passes a threshold or memory grows
  with the file. Measured peak RSS stays ~205 MB at 100k and ~230 MB at 1M rows.
- **No `/usr/bin/time` in the sandbox.** Sample `VmRSS` from `/proc/<pid>/status` in a loop to measure
  peak memory.
- A previous session was cut off by a usage limit before committing; the uncommitted worktree survived.
  Commit as soon as something builds.

## Process
- **A previous agent session was cut off before committing** and the next one had to reconstruct state
  from an uncommitted worktree. Commit a `wip:` checkpoint as soon as something builds, and squash later.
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

## Verification patterns
- **Two independent implementations agreeing is the strongest test we have.** The generator records
  ground truth for every injected defect; `GroundTruthCrossCheckTests` reads generated files with the
  real ingestion engine and requires zero missed defects, zero false alarms and identical coverage
  statuses. Any rule change in either side that the docs don't back up fails this test.
- `CA1859` fires when a test declares a local as an interface but assigns a concrete type: use `var`.
