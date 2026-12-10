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
- `TreatWarningsAsErrors` + `AnalysisLevel=latest-recommended` flags underscores in xUnit test names
  (CA1707). Suppressed for `tests/**` in `.editorconfig` instead of renaming tests.
- `InvariantGlobalization=true` makes `{x:C0}` render `¤`. Format money as `${x:N0}`.
- Central Package Management (`Directory.Packages.props`): never put `Version=` on a `PackageReference`;
  add the version centrally. Prevents parallel branches from drifting package versions.

## Process
- Parallel work streams only stay conflict-free if shared contracts land first. M0 ships the
  ingestion interfaces, `docs/API.md`, and `docs/DATA_FORMATS.md` before any implementation starts.
- Pre-create every project in the `.sln` in the scaffold PR so feature branches never edit the `.sln`.
