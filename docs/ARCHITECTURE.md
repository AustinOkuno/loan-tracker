# Architecture

Loan Insurance Tracker models a slice of what a lender-placed insurance (LPI) servicer does: banks
send portfolio files, we normalize them, and we continuously answer "which loans' collateral is not
properly insured, and what should happen next?"

```mermaid
flowchart LR
  subgraph Lenders
    ACB[ACB<br/>CSV] --- HCFCU[HCFCU<br/>JSON] --- GCS[GCS<br/>XML]
  end
  Lenders -->|upload / inbox folder| API
  subgraph Backend [.NET 10]
    API[ASP.NET Core API] --> ING[Ingestion engine<br/>parse → map → validate]
    ING --> PROF[(Lender profiles<br/>config/lenders/*.json)]
    API --> IMP[Import service<br/>dedupe, batch stats]
    IMP --> DB[(PostgreSQL)]
    EVAL[Coverage evaluator<br/>pure domain rules] --> DB
    JOB[Daily re-evaluation job] --> EVAL
    IMP --> EVAL
  end
  DB --> API
  API --> WEB[React + TypeScript dashboard]
```

## Projects

| Project | Responsibility | Depends on |
|---|---|---|
| `LoanTracker.Domain` | Entities and the pure `CoverageEvaluator` (status + LPI stage rules) | none |
| `LoanTracker.Ingestion` | Streaming CSV/JSON/XML parsers, lender profiles, mapping, validation | Domain |
| `LoanTracker.Infrastructure` | EF Core `LoanTrackerDbContext`, migrations, bulk upsert, import service, queries | Domain, Ingestion |
| `LoanTracker.Api` | Minimal API endpoints, OpenAPI, background re-evaluation job, inbox folder watcher | all above |
| `tools/LoanTracker.DataGen` | Realistic lender files with injected, labeled defects | Domain, Ingestion |
| `tools/LoanTracker.Bench` | End-to-end throughput and validation accuracy measurements | Ingestion, Infrastructure, DataGen |
| `web/` | Vite + React + TypeScript dashboard | API contract (`docs/API.md`) |
| `e2e/` | Playwright end-to-end tests against the running compose stack | web + API |

## Key decisions

1. **Profiles are data.** Each lender's layout is a JSON profile mapping its fields to a canonical
   model. Three very different formats (flat CSV, nested JSON, namespaced XML with attributes) prove
   the abstraction. New lender = new profile + sample file + tests.
2. **Streaming end to end.** Parsers yield records (`IAsyncEnumerable`) and the importer writes in
   chunks, so memory stays flat for million-row files. Parsing and writing overlap: the import thread
   parses and validates into 5k-row chunks on a bounded channel while three connections upsert chunks
   in parallel (binary COPY into a temp stage, one set-based upsert, policy COPY). Measured in
   [`BENCHMARKS.md`](BENCHMARKS.md).
3. **Validation is per record, never per file.** One bad row should not block 99,999 good ones. Every
   rejected row is stored with a stable error code, field, and raw value so an integration analyst can
   send the bank a precise defect report. Only structurally unreadable files fail as a whole.
4. **Coverage status is denormalized.** `CoverageEvaluator` is pure and exhaustively unit tested. Its
   result is stored on each loan at import time and refreshed daily (statuses change as time passes:
   expiring today becomes lapsed tomorrow). This keeps dashboard queries as indexed SQL filters.
5. **Idempotent imports.** Files are hashed (SHA-256); exact re-sends are detected. Loans upsert on
   `(lender_id, loan_number)` and their policy set is replaced, so replaying a file is safe. Loans whose
   content (including a hash of the policy set) is identical are skipped without writing, so the
   typical daily snapshot, mostly unchanged, costs little more than parsing it.
6. **Testable time.** All "today" logic goes through `TimeProvider`, so tests pin the date.
7. **Two ways in, one pipeline.** Files arrive by upload (`POST /api/imports`) or by an SFTP-style drop
   into `<inbox>/<LENDERCODE>/`. `InboxWatcherService` polls (not `FileSystemWatcher`, which misses events
   on bind mounts and network shares), waits until a file stops growing, imports it through the same
   `ImportService`, and moves it to `processed/` or `failed/`. See `docs/DEPLOYMENT.md`.
8. **Ship as containers.** `docker-compose.yml` runs PostgreSQL, the API (non-root, `/health` healthcheck)
   and nginx serving the dashboard; CI builds it and runs the Playwright suite against it.

## Coverage rules (summary)

- Hazard coverage is always required; flood is required when the FEMA zone starts with `A` or `V`.
- Per required coverage: no policy → **Missing**; nothing in force now but a past policy → **Lapsed**;
  in-force coverage below principal balance → **Underinsured**; in force but ending within 30 days with
  no renewal on file → **ExpiringSoon**; else **Compliant**. Loan status = worst finding.
- LPI stage after a lapse: days 0–29 **FirstNotice**, 30–44 **SecondNotice**, 45+ **ForcePlace**.
  Missing coverage with no history goes to ForcePlace review.

See `src/LoanTracker.Domain/Coverage/CoverageEvaluator.cs` and its tests for the exact behavior.

## Data model

```mermaid
erDiagram
  LENDER ||--o{ LOAN : services
  LOAN ||--o{ INSURANCE_POLICY : "insured by"
  LENDER ||--o{ IMPORT_BATCH : sends
  IMPORT_BATCH ||--o{ IMPORT_ERROR : "rejected rows"
  LOAN { bigint id string loan_number decimal principal_balance string flood_zone int coverage_status int lpi_stage date coverage_ends_on date lapsed_since }
  INSURANCE_POLICY { bigint id int coverage_type decimal coverage_amount date effective_date date expiration_date date cancellation_date }
  IMPORT_BATCH { bigint id string sha256 int status int total_rows int accepted_rows int rejected_rows bigint duration_ms }
  IMPORT_ERROR { bigint id int row_number string field string code string message }
```
