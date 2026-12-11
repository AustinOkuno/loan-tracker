# Roadmap

Status legend: ✅ done · 🚧 in progress · ⏳ planned. The agent working on this repo updates this file
in every PR that changes scope.

## Milestones (as executed)

| # | Milestone | Status |
|---|---|---|
| M0 | Scaffold: solution, domain model, coverage rules + tests, ingestion contracts, CI, docs | ✅ |
| M1 | Ingestion engine: CSV/JSON/XML streaming parsers, lender profiles, mapping, validation | ✅ |
| M2 | Persistence + API: EF Core/PostgreSQL schema, bulk upsert import, dashboard/loan/import endpoints, daily coverage re-evaluation job, Testcontainers tests | ✅ |
| M3 | Data generator with labeled defects + benchmark harness (rows/sec, detection precision/recall) | ✅ |
| M4 | React + TypeScript dashboard (summary, at-risk loans, loan detail, import upload + error report) | ✅ |
| M5 | Docker Compose stack, Playwright e2e in CI, inbox-folder watcher, daily re-evaluation job | ✅ |
| M6 | README with screenshots and measured results, deployment docs | ✅ |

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
- Day 5: README with screenshots, architecture diagram; demo script.

## Phase 2 backlog (prioritized)
1. Import detail page for a `Duplicate` batch: explain the re-send and link to the original batch.
2. Coverage re-evaluation is now the slowest per-loan step (~10–12k loans/s): use the staging-table approach from imports.
3. Notice letter generation (PDF) for FirstNotice / SecondNotice loans, with an audit trail of sent notices.
4. Per-lender data quality trend chart (error rate per import over time) on the dashboard.
5. API key per lender + audit log; rate limiting on uploads.
6. Writer count and chunk size as settings; publish images to GHCR on `main`; buildx layer caching in CI.
7. A fourth lender with a fixed-width file to prove the profile model extends (needs a fixed-width parser).
8. Loans page: keep the search box in sync on browser back/forward.
9. ~~Public demo deployment~~ Done as a static GitHub Pages demo (in-browser mock API). Still open: a hosted full-stack demo (API + PostgreSQL) with a seeded read-only dataset.
