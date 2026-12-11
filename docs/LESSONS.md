# Lessons learned

A running log of mistakes, walls, and patterns discovered while building this repo. The agent reads
this before each work session and appends to it after. Newest first within each section.

## Environment and tooling
- **Sandbox cannot reach `dot.net`/`builds.dotnet.microsoft.com`** (proxy 403). Install the SDK from
  Ubuntu's archive instead: `apt-get install dotnet-sdk-10.0` (Ubuntu 24.04 ships .NET 8 and 10).
  GitHub Actions runners can use `actions/setup-dotnet` normally.
- **Docker daemon is not running by default** in the sandbox: start it with `dockerd &` before
  Testcontainers tests. Local PostgreSQL 16 binaries also exist at `/usr/lib/postgresql/16/bin`.
- **`docker build` in the sandbox works with the proxy CA injected at build time.** Containers do not
  trust the agent proxy, so NuGet fails with `UntrustedRoot` and npm dies. For local verification only,
  generate a throwaway Dockerfile variant that adds `COPY --from=ca ca-bundle.crt ...` (plus
  `update-ca-certificates`, or `NODE_EXTRA_CA_CERTS` for npm) and build with
  `--build-context ca=/root/.ccr --network host --build-arg HTTPS_PROXY=$HTTPS_PROXY`. The committed
  Dockerfiles stay clean; everything else in them is exercised for real.
- **Docker Hub rate-limits the sandbox (429)** after a few pulls. Reuse images already present
  (`inbox-init` runs on `postgres:16-alpine` for that reason) and, to refresh a web build without a pull,
  `docker cp web/dist/. <web container>:/usr/share/nginx/html/`.
- **Playwright with a system Chrome** (`PW_CHROME_PATH=/usr/bin/google-chrome`) works through
  `launchOptions.executablePath`, but `video` needs Playwright's own ffmpeg download, so the config turns
  video off in that mode.
- **First push to an empty repo** prints `push negotiation failed`; it still succeeds. Verify with
  `git ls-remote origin`.

## .NET
- **Since .NET 10, `BackgroundService.StartAsync` runs `ExecuteAsync` on the thread pool**, so nothing
  in it has happened when `StartAsync` returns (earlier versions ran it synchronously up to the first
  `await`). Tests must wait for the effect (poll) instead of asserting right after start.
- **A timer binds to the `FakeTimeProvider` that was current when it was created.** `ApiFactory.ResetAsync`
  swaps in a new fake per test, so a hosted service's `PeriodicTimer` created at host start never fires
  again. Background-loop tests construct the service with their own `FakeTimeProvider`; scan logic is
  tested by calling `ScanAsync` directly.
- **The .NET runtime images have no curl or wget.** The API healthcheck uses bash:
  `exec 3<>/dev/tcp/127.0.0.1/8080 && printf 'GET /health HTTP/1.0\r\n\r\n' >&3 && head -n1 <&3 | grep -q ' 200 '`.
- **Non-root containers vs. bind mounts.** The API runs as UID 1654; a host `./inbox` created by Docker is
  root-owned, so the watcher could not create `processed/`. A one-shot `inbox-init` service (root) creates
  the lender folders and makes them writable before the API starts (`service_completed_successfully`);
  `docker compose up --wait` accepts the exited one-shot dependency.
- **Import performance, before → after (M3 bench, 100k rows, 4 cores, details in `docs/BENCHMARKS.md`).**
  First import CSV ~9.6k → 26.0k rows/s; an unchanged re-import ~9.2k → 71.9k rows/s.
  What helped, in order of effect: (1) *overlapping parse and write* with a bounded `Channel` and
  **3 writer connections** (PostgreSQL does per-row index/FK work in one backend; extra backends scale it
  until cores run out: 1→2→3 writers ≈ 9.5k→15k→21k, a 4th gave nothing); (2) *not rewriting unchanged
  loans* (`ON CONFLICT … DO UPDATE … WHERE (row) IS DISTINCT FROM (excluded)` plus a read-only
  `DELETE FROM stage USING loans` pre-filter, because ON CONFLICT **locks every conflicting row even when
  the WHERE skips it**, dirtying every heap page); (3) a `policy_set_hash` on loans so unchanged policy
  sets need no read; (4) dropping the FK on the provenance column `last_import_batch_id` (~12%).
  What did not help: `synchronous_commit = off` (only ~20 commits per 100k rows), a larger GIN pending
  list, 20k-row chunks (writers idle at the tail), swapping the loan-number trigram GIN for a btree
  (within noise once parallel; kept for 1-2 char prefix search). Biggest remaining cost: **per-row FK
  checks** (`insurance_policies.loan_id` alone ≈ 2.4 s → 0.5 s of policy COPY when dropped) — kept on
  purpose for integrity. JSON/XML first imports reach ~22-23k (more policies per loan). Follow-up:
  the daily re-evaluation job (EF tracked pages) is now the slowest per-loan path at ~10-12k loans/s; a
  set-based rewrite would follow the same stage + `IS DISTINCT FROM` pattern. Measure one change at a time with ≥2 warm runs: the shared sandbox varies ±10-15%.
- **A trace beats guessing.** Temporary `Stopwatch` sums per phase (stage COPY / upsert / policy COPY /
  commit / producer wait) showed the producer waited 70% of the time on one writer, which made "add
  writers" obvious; `log_min_duration_statement` in the container showed per-statement costs.
- **Parallel writers need a failure story.** The first writer that fails completes the channel with its
  exception (`TryComplete(ex)` returns true only once), so the producer's `WriteAsync` throws
  `ChannelClosedException` and other writers stop; report that first exception (others rethrow it or a
  wrapper). A regression test feeds an over-long value into chunk 1 of 8 and asserts the request returns
  instead of hanging. Chunks committed by other writers stay applied; counters must sum only them.
- **Date-relative text defeats change detection.** Coverage reasons say "ends in 18 days", so expiring
  and lapsed loans differ every day; that is correct (the daily job rewrites them too) but means "next
  day, same file" is ~85% unchanged, not 100%. The bench's "unchanged" scenario uses the same as-of date.
- **Sync `XmlReader` on local streams is ~1.35x faster** than async (`XNode.ReadFrom` vs `ReadFromAsync`),
  confirmed by the bench (~90k → ~123k rows/s). The parser picks sync for `FileStream`/`MemoryStream` and
  the importer spools other streams (uploads) to a temp file; a non-seekable test stream that throws on
  sync `Read` keeps the async path honest.
- **`dotnet ef migrations remove` connects to the database** to check whether it was applied; use
  `--force` when no database is running. EF cannot model expression indexes: create them with
  `migrationBuilder.Sql` (and drop them in `Down`); `has-pending-model-changes` stays clean.
- **Unnamed (non-prepared) Npgsql statements are planned with their parameter values**, so
  `upper(loan_number) LIKE @p` can use a `text_pattern_ops` btree range scan; verified with `EXPLAIN`
  of a `PREPARE`d statement as well (custom plan).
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
- **Another agent shares the machine (Docker, Playwright).** Benchmarks taken while it runs are noisy;
  report medians of several runs and re-run A/B comparisons back to back before believing a <15% delta.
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
## Frontend
- **Vitest drops multipart file names under jsdom.** Vitest converts jsdom `FormData` to Node's for
  `fetch` but turns each `File` into a bare `Blob`, so MSW sees the upload as `blob` and the
  extension check fails. `src/test/setup.ts` wraps `fetch` (after `server.listen()`, so it sits
  outside MSW) and re-appends file entries as Node Blobs with an explicit file name. Also, in MSW
  handlers check `typeof file !== 'string'` rather than `instanceof File` (different realm).
- **Recharts 3 deprecates `<Cell>`.** Color bars per datum with the `shape` prop
  (`shape={(p) => <Rectangle {...p} fill={...} />}`); typescript-eslint's `no-deprecated` fails the
  lint otherwise.
- **`react-refresh/only-export-components`** fails when a component file also exports helpers or
  constants. Keep helpers in `lib/` (`errorMessage` lives in `lib/errors.ts`, chart chrome in
  `charts/theme.ts`).
- **Compact currency needs `minimumFractionDigits: 0`**, or `Intl` keeps USD's two-digit minimum
  and prints `$950.0K`. A unit test now pins it.
- **Accessible names drop leading whitespace in nested spans**: `Table<span class="sr-only"> view
  of X</span>` became "Tableview of X". Use `aria-label` and keep the visible text inside the label.
- **Full-page screenshots re-trigger chart animations** (the viewport resize makes
  `ResponsiveContainer` re-measure), so bars and labels were missing. Charts skip animation under
  `prefers-reduced-motion`; take screenshots with Playwright's `reducedMotion: 'reduce'`.
- **`docker build` of `web/` cannot `npm ci` in the sandbox** (the container does not get the agent
  proxy CA, and npm dies with "Exit handler never called"). The nginx config was checked by running
  `nginx:alpine` with `nginx.conf` and the local `dist/` mounted (`--add-host api:127.0.0.1`).
- **The Recharts bundle is ~430 kB.** Vendor chunks (`charts`, `react`, `vendor`) via
  `build.rolldownOptions.output.codeSplitting.groups` keep every chunk under Vite's 500 kB warning
  and keep vendor code cached across app deploys.
- **MSW 3 serves the worker from its Vite plugin** (`msw/vite`, `mode: 'worker-only'`), so there
  is no `public/mockServiceWorker.js` to commit or keep in sync.


## Verification patterns
- **End-to-end tests against the real API found a bug the MSW mock hid.** The mock answered a duplicate
  upload with the *original* batch, while the API records the re-send as a new zero-count batch with
  `duplicateOfBatchId`; the UI said "already imported as batch #<new id>" and presented the zeros as "the
  original results". Mocks must mirror `docs/API.md` exactly, and at least one test layer must hit the
  real API.
- **E2E assertions must not depend on the calendar.** The ACB sample's `FUTURE_DATE` row stops being
  future in 2027, so the suite checks that the UI shows the API's own counts plus a few date-independent
  codes, and uploads a run-specific variant of the sample (one valid balance changed) so re-runs against
  a long-lived stack do not turn into `Duplicate`.
- **Two independent implementations agreeing is the strongest test we have.** The generator records
  ground truth for every injected defect; `GroundTruthCrossCheckTests` reads generated files with the
  real ingestion engine and requires zero missed defects, zero false alarms and identical coverage
  statuses. Any rule change in either side that the docs don't back up fails this test.
- `CA1859` fires when a test declares a local as an interface but assigns a concrete type: use `var`.
- **Process-wide memory assertions need isolation.** `GC.GetTotalMemory` counts allocations from test
  classes xUnit runs in parallel, so the 1M-record JSON flat-memory test reported 18 MB "growth" on a
  2-core CI runner once more tests existed. Fix: put such tests in a collection with
  `DisableParallelization = true` instead of loosening the threshold.

## Coordination (parallel agents)
- **Branches based on a commit that was later squash-merged have no common history with `main`.**
  `git merge origin/main` then conflicts on every file. Use `git rebase --onto origin/main <old-base>`.
- **Docs tables conflict on every merge** when each agent marks its own milestone. Union-resolving
  produced duplicate rows; now only one session owns the table and a script keeps the most advanced row.
- **Mocks drift from the real API.** The dashboard's MSW mock returned the original batch for a duplicate
  upload while the API returns a new batch with `duplicateOfBatchId`; only the Playwright run against the
  real stack caught it. Run the UI against the real API before merging frontend work.
- **Sandbox restarts stop Docker.** Integration tests then all fail in < 1 s with no assertion output;
  check `docker ps` before reading anything into a red integration run.

## Deployment
- **A static demo can reuse the MSW handlers without a service worker.** `getResponse(handlers, request)`
  from `msw` answers a `Request` directly, so `VITE_DEMO=true` swaps `fetch` for an in-browser handler call
  and the demo deploys to GitHub Pages with no backend. Sample-file imports replay results captured from
  the real API (`web/src/demo/sampleResults.json`); regenerate them if validation rules change.
- **jsdom drops `File` names in `FormData`**, so multipart upload tests in Vitest get a 400 from the
  handler. Build the multipart body by hand in tests.
- **The agent proxy blocks repo settings APIs** (description/homepage PATCH, topics PUT, Pages API) and
  branch deletion. Those need the owner's browser session; ask once with exact values.
- **SPA deep links on GitHub Pages** need `404.html` copied from `index.html` and the router `basename`
  taken from `import.meta.env.BASE_URL`.
