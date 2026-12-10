# Loan Insurance Tracker

C#/.NET service that ingests loan files from lenders (CSV, XML, JSON), validates and maps them into PostgreSQL, and flags loans with lapsed or expiring insurance on a React dashboard.

Work in progress: see [docs/ROADMAP.md](docs/ROADMAP.md).

## Quick start

```bash
docker compose up -d --build --wait   # PostgreSQL + API + dashboard on http://localhost:8080
docker compose run --rm seed          # optional demo data, delivered through the inbox folder
```

Deployment, the inbox folder and the Playwright suite: [docs/DEPLOYMENT.md](docs/DEPLOYMENT.md).
