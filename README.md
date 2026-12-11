# Loan Insurance Tracker

[![CI](https://github.com/AustinOkuno/loan-tracker/actions/workflows/ci.yml/badge.svg)](https://github.com/AustinOkuno/loan-tracker/actions/workflows/ci.yml)
![.NET 10](https://img.shields.io/badge/.NET-10_LTS-512BD4)
![PostgreSQL 16](https://img.shields.io/badge/PostgreSQL-16-336791)
![React 19 + TypeScript](https://img.shields.io/badge/React_19-TypeScript-3178C6)
[![Live demo](https://img.shields.io/badge/live_demo-open-2ea44f)](https://austinokuno.github.io/loan-tracker/)

A collateral insurance tracking service of the kind a **lender-placed insurance (LPI)** servicer runs.
Banks send loan portfolio files in different formats (CSV, JSON, XML). The service validates and maps
them into PostgreSQL, works out which loans have **lapsed, expiring, missing or insufficient hazard and
flood insurance**, moves them through the LPI notice workflow (first notice → second notice →
force-placement), and shows it all on a React dashboard.

All banks, borrowers and carriers in this repo are fictional; data is generated.

**[Try the live demo](https://austinokuno.github.io/loan-tracker/)**: a static build of the dashboard with a
generated 6,400-loan portfolio. API calls are answered in the browser by the same mock handlers the
frontend tests use, and the three sample lender files on the Imports page return the exact results the
real .NET API produces for them. Run the full stack locally with Docker (below).

![Dashboard](docs/screenshots/dashboard.png)

## Results

| | |
|---|---|
| **Import throughput** (100k-row file, end to end into PostgreSQL) | **26,000 rows/s** first import (CSV), **72,000 rows/s** unchanged re-import; 2.7x and 7.8x faster than the first version |
| **Parse + validate** (no database) | 180k rows/s CSV, 105k JSON, 108k XML, flat memory on 1M-record files |
| **Validation accuracy** (600k generated rows, 13 defect types) | **18,000 / 18,000** injected defects caught, **0 false alarms**; coverage status matches ground truth for all 291,000 stored loans |
| **Tests** | 299 unit · 66 integration (real PostgreSQL via Testcontainers) · 40 frontend · 9 Playwright end-to-end, all in CI |

How these are measured and how to reproduce them: [docs/BENCHMARKS.md](docs/BENCHMARKS.md).

## What it does

- **Ingests three very different lender formats** through data-driven mapping profiles
  ([`config/lenders/`](config/lenders)): a flat CSV with column groups per policy, nested JSON, and
  namespaced XML with attributes. Onboarding a new bank is a JSON profile plus tests, not new code.
- **Validates every record** against 14 documented rules (required fields, dates, amounts, USPS state
  codes, ZIP/ZIP+4, FEMA flood zones, date order, balance limits, duplicates, incomplete policies, ...).
  Bad rows are rejected with a stable error code, field and raw value; good rows still import. The error
  report downloads as CSV to send back to the bank.
- **Evaluates insurance compliance** with pure, table-tested domain rules: hazard is always required,
  flood is required in FEMA A/V zones; coverage must be in force and at least the principal balance;
  30-day expiration window; LPI stages at 0 / 30 / 45 days lapsed.
- **Accepts files two ways**: HTTP upload, or an SFTP-style inbox folder (`inbox/<LENDER>/`) that a
  background service polls, imports and archives to `processed/` or `failed/`.
- **Stays correct over time**: a daily job re-evaluates every loan, because "expiring" becomes "lapsed"
  without any new file arriving. Re-sent files are detected by SHA-256; unchanged loans are skipped.

| Loans needing attention | Loan detail |
|---|---|
| ![Loans](docs/screenshots/loans.png) | ![Loan detail](docs/screenshots/loan-detail.png) |

| Import error report | Imports |
|---|---|
| ![Import detail](docs/screenshots/import-detail.png) | ![Imports](docs/screenshots/imports.png) |

## Architecture

```mermaid
flowchart LR
  subgraph Lenders
    ACB[ACB · CSV] --- HCFCU[HCFCU · JSON] --- GCS[GCS · XML]
  end
  Lenders -->|HTTP upload| API
  Lenders -->|inbox folder| W[Inbox watcher]
  W --> IMP
  subgraph Backend [.NET 10]
    API[ASP.NET Core minimal API] --> IMP[Import service]
    IMP --> ING[Ingestion engine<br/>stream → map → validate]
    ING --> PROF[(Lender profiles)]
    IMP -->|COPY + upsert, 3 parallel writers| DB[(PostgreSQL 16)]
    EVAL[Coverage evaluator<br/>pure domain rules] --> IMP
    JOB[Daily re-evaluation] --> DB
  end
  DB --> API --> WEB[React + TypeScript dashboard]
```

Design decisions and the data model: [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).

| Layer | Tech |
|---|---|
| Backend | C# 13 / .NET 10 LTS, ASP.NET Core minimal APIs, EF Core 10 + Npgsql (binary `COPY` for bulk writes), CsvHelper, `System.Text.Json`, `XmlReader`, OpenAPI + Scalar |
| Database | PostgreSQL 16 (upsert with change detection, `text_pattern_ops` and trigram indexes) |
| Frontend | React 19, TypeScript (strict), Vite, TanStack Query, React Router, Recharts, MSW |
| Testing | xUnit, Testcontainers, `FakeTimeProvider`, Vitest + Testing Library, Playwright |
| Delivery | Docker multi-stage images (non-root), Docker Compose, GitHub Actions (build, format, unit, integration, web, image smoke test, e2e) |

## Run it

Requires Docker.

```bash
git clone https://github.com/AustinOkuno/loan-tracker && cd loan-tracker
docker compose up -d --build --wait      # PostgreSQL + API + dashboard
docker compose run --rm seed              # optional: generate demo files and drop them in the inbox
```

Open http://localhost:8080 for the dashboard and http://localhost:5080/scalar for the API reference.
Try uploading [`samples/ACB_portfolio_20261201.csv`](samples/ACB_portfolio_20261201.csv) on the
Imports page to see row-level validation errors. More (inbox, e2e, deploying to a VM or the cloud):
[docs/DEPLOYMENT.md](docs/DEPLOYMENT.md).

### Develop

```bash
# .NET 10 SDK, Node 22, Docker (for integration tests)
dotnet build && dotnet test                                    # unit + integration
dotnet run --project src/LoanTracker.Api                       # API on :5080 (needs PostgreSQL on :5432)
cd web && npm ci && npm run dev                                # dashboard on :5173, proxies /api
npm run dev:mock                                               # dashboard with mock data, no backend
dotnet run --project tools/LoanTracker.DataGen -- --lender all --rows 100000   # generate lender files
dotnet run -c Release --project tools/LoanTracker.Bench        # benchmarks
```

## Repository layout

```
src/LoanTracker.Domain          entities + CoverageEvaluator (pure rules)
src/LoanTracker.Ingestion       lender profiles, streaming CSV/JSON/XML parsers, validation
src/LoanTracker.Infrastructure  EF Core, migrations, bulk import pipeline, re-evaluation
src/LoanTracker.Api             minimal API endpoints, inbox watcher, daily job
tools/LoanTracker.DataGen       realistic lender files with labeled defects (ground truth)
tools/LoanTracker.Bench         throughput and accuracy benchmarks
tests/                          xUnit unit and Testcontainers integration tests
web/                            React + TypeScript dashboard
e2e/                            Playwright tests against the Docker Compose stack
config/lenders/  samples/       mapping profiles and golden sample files
docs/                           architecture, API contract, data formats, benchmarks, roadmap, lessons
```

## Docs

[Architecture](docs/ARCHITECTURE.md) · [API contract](docs/API.md) · [Lender file formats and validation rules](docs/DATA_FORMATS.md) ·
[Benchmarks](docs/BENCHMARKS.md) · [Deployment](docs/DEPLOYMENT.md) · [Roadmap and week-by-week plan](docs/ROADMAP.md) ·
[Lessons learned](docs/LESSONS.md)

## How this was built

Built with an AI-assisted, agentic workflow: contracts first (`docs/API.md`, `docs/DATA_FORMATS.md`),
then parallel work streams (ingestion, persistence/API, data generator, dashboard) merged through small
pull requests that each had to pass CI. [`CLAUDE.md`](CLAUDE.md) holds the working rules, and
[`docs/LESSONS.md`](docs/LESSONS.md) records every mistake and wall hit along the way (an invalid CI
workflow, a CI-only memory-test flake, a duplicate-upload bug caught by the e2e suite) so the next
iteration avoids them.
