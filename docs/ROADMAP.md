# Roadmap

Status legend: ✅ done · 🚧 in progress · ⏳ planned. The agent working on this repo updates this file
in every PR that changes scope.

## Milestones (as executed)

| # | Milestone | Status |
|---|---|---|
| M0 | Scaffold: solution, domain model, coverage rules + tests, ingestion contracts, CI, docs | ✅ |
| M1 | Ingestion engine: CSV/JSON/XML streaming parsers, lender profiles, mapping, validation | ✅ |
| M2 | Persistence + API: EF Core/PostgreSQL schema, bulk upsert import, dashboard/loan/import endpoints, daily coverage re-evaluation job, Testcontainers tests | ✅ |
| M3 | Data generator with labeled defects + benchmark harness (rows/sec, detection precision/recall) | 🚧 generator done (`tools/LoanTracker.DataGen`); bench pending |
| M4 | React + TypeScript dashboard (summary, at-risk loans, loan detail, import upload + error report) | ⏳ |
| M5 | Docker Compose stack, Playwright e2e in CI, inbox-folder watcher, daily re-evaluation job | ⏳ |
| M6 | README with screenshots and measured results, deployment, resume bullets | ⏳ |

## Week-by-week plan (for a student building this by hand, ~10–12 h/week)

**Week 1: core domain and ingestion**
- Day 1–2: solution layout, CI, domain entities, `CoverageEvaluator` with table-driven tests.
- Day 3–5: CSV parser + ACB profile + validation rules; JSON and XML parsers; golden-file tests per lender.
- Deliverable: `dotnet test` green with ~100 unit tests; sample files for all three lenders parse.

**Week 2: persistence, API, data**
- Day 1–2: EF Core model, migrations, bulk upsert with PostgreSQL `COPY`; import service with batch stats.
- Day 3: API endpoints + OpenAPI; Testcontainers integration tests.
- Day 4–5: data generator with injected defects; benchmark harness; record rows/sec and detection accuracy.
- Deliverable: import a 100k-row file through the API, numbers recorded in README.

**Week 3: dashboard, e2e, polish**
- Day 1–3: React dashboard (KPI tiles, at-risk table with filters, loan detail, import page + error report).
- Day 4: Docker Compose, Playwright e2e in CI.
- Day 5: README with screenshots, architecture diagram, resume bullets; demo script for interviews.

## Backlog / ideas
- SFTP-style inbox folder watcher (BackgroundService + FileSystemWatcher) for hands-off ingestion.
- Notice letter generation (PDF) for FirstNotice/SecondNotice loans.
- Per-lender data quality trend chart (error rate over time).
- Auth (API key per lender) and audit log.
