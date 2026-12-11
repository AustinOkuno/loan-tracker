# Resume bullets and talking points

## Bullets (pick 3–4)

**Loan Insurance Tracker** — C#, .NET 10, ASP.NET Core, PostgreSQL, React, TypeScript, Docker, GitHub Actions
· github.com/AustinOkuno/loan-tracker

- Built a .NET 10 service that ingests lender loan portfolios in CSV, JSON and XML through data-driven
  mapping profiles, validating 14 business rules per record and loading **26k rows/s** into PostgreSQL
  via binary COPY and parallel upserts (**2.7x** faster than the first version; **7.8x** on unchanged re-imports).
- Implemented lender-placed insurance compliance rules (hazard/flood requirements, FEMA zones,
  underinsurance, 30-day expiration, notice → force-place stages) as pure, table-tested domain logic,
  refreshed daily by a background job.
- Wrote a synthetic data generator with labeled defects and a benchmark harness proving **100% recall
  and 0 false alarms** on 18,000 injected errors across 13 defect types in 600k records.
- Delivered a React + TypeScript dashboard (KPIs, at-risk loans, row-level error reports exportable to
  CSV), an SFTP-style inbox folder integration, and a Docker Compose stack.
- Automated quality gates in GitHub Actions: 299 unit, 66 Testcontainers integration, 40 frontend and
  9 Playwright end-to-end tests, plus container image smoke tests on every pull request.

### Tailored one-liners
- **SWBC Integration Analyst**: "Mapped three bank file formats (CSV/JSON/XML) onto one canonical SQL
  model with config-driven field mapping and a row-level error report lenders can act on."
- **SWBC Quality Engineering**: "Built a ground-truth test harness (generated data + injected defects)
  and Playwright e2e suite that caught a duplicate-upload bug unit tests with mocks missed."
- **SWBC DevOps**: "Containerized a .NET/React/PostgreSQL stack (non-root images, healthchecks,
  Compose) with a 6-job GitHub Actions pipeline including image smoke tests and browser e2e."
- **Symbotic / other C# roles**: lead with the throughput bullet and the parallel COPY pipeline.

## Be ready to explain (interview prep)

Walk through these files yourself before an interview, and be able to draw the architecture diagram.
1. `src/LoanTracker.Domain/Coverage/CoverageEvaluator.cs`: why expiration is exclusive, why status is
   the worst finding, how LPI stages work. Know what lender-placed insurance is and why a lender cares.
2. `src/LoanTracker.Infrastructure/Importing/`: staging table + `COPY`, `ON CONFLICT ... WHERE IS DISTINCT
   FROM`, why three writers and not four, what happens if a file fails halfway.
3. `config/lenders/*.json` + `docs/DATA_FORMATS.md`: how a new bank is onboarded.
4. `tests/LoanTracker.UnitTests/DataGen/GroundTruthCrossCheckTests.cs`: why two independent
   implementations agreeing is strong evidence.
5. `docs/LESSONS.md`: pick two real problems and tell the story (symptom → root cause → fix → prevention).

Likely questions: "Why PostgreSQL COPY instead of EF SaveChanges?", "How do you keep the dashboard
correct when no new file arrives?", "How would you add a fourth bank that sends fixed-width files?",
"What would you change to handle 50M loans?", "How do you know your validator is right?"

## 60-second demo script
1. `docker compose up -d --build --wait && docker compose run --rm seed`
2. Dashboard: "22% of loans need attention, here is the principal at risk and the LPI pipeline."
3. Loans → filter Lapsed → open one: "hazard lapsed 120 days, so it's in force-place review."
4. Imports → upload `samples/ACB_portfolio_20261201.csv`: "5 good rows imported, 7 rejected, each with
   a code and the raw value. I can download this report and send it to the bank."
5. Show the CI run and BENCHMARKS.md numbers.
