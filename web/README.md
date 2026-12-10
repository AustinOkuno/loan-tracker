# Loan Insurance Tracker: web dashboard

React 19 + TypeScript (strict) single-page app for the Loan Insurance Tracker API. It shows portfolio
insurance compliance, the loans that need attention, the lender-placed insurance (LPI) pipeline, and
the quality of every imported lender file.

![Dashboard](../docs/screenshots/dashboard.png)

| Page                               | What it shows                                                                                                                                                                                                                              |
| ---------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| **Dashboard** (`/`)                | KPI tiles (total loans, needs attention, principal at risk, force-place review), loans by coverage status, status by lender (stacked), coverage expiring within 30/60/90 days, LPI pipeline, recent imports. Every chart has a table view. |
| **Loans** (`/loans`)               | Filterable, sortable, paged table. Status multi-select, LPI stage, lender, debounced search. All filters live in the URL, so any view can be bookmarked or shared.                                                                         |
| **Loan detail** (`/loans/:id`)     | Borrower, property and loan facts, coverage findings per required coverage, and policies with an in-force indicator.                                                                                                                       |
| **Imports** (`/imports`)           | Upload form (lender list from `/api/lenders`; the file picker only accepts that lender's format), the import result (throughput, error rate, errors by code), and import history.                                                          |
| **Import detail** (`/imports/:id`) | Batch summary and a paged error report you can filter by code and download as CSV.                                                                                                                                                         |

## Stack

- **Vite 8**, **React 19**, **TypeScript 6** (`strict`, `noUncheckedIndexedAccess`)
- **React Router 8** (data router), **TanStack Query 5** for server state
- **Tailwind CSS 4** for styling, **Recharts 3** for charts, **lucide-react** icons
- **MSW 3** mock API, shared by the tests and by `npm run dev:mock`
- **Vitest 5** + Testing Library + jsdom; **ESLint 10** (typescript-eslint strict type-checked,
  react-hooks) and **Prettier**

## Getting started

Requires Node 22.12 or later.

```bash
npm ci
npm run dev:mock   # no backend needed: the API is served by MSW in the browser
npm run dev        # proxies /api and /health to the API at http://localhost:5080
```

Open http://localhost:5173.

| Variable            | Used by                | Default                         | Purpose                                               |
| ------------------- | ---------------------- | ------------------------------- | ----------------------------------------------------- |
| `VITE_API_PROXY`    | dev and preview server | `http://localhost:5080`         | Where `/api` and `/health` are proxied                |
| `VITE_API_BASE_URL` | build                  | empty (same origin)             | API origin when the UI and API are on different hosts |
| `VITE_USE_MOCKS`    | dev server             | `false` (`true` in `.env.mock`) | Serve the API from MSW                                |

## Scripts

| Script              | What it does                                           |
| ------------------- | ------------------------------------------------------ |
| `npm run dev`       | Vite dev server with the API proxy                     |
| `npm run dev:mock`  | Vite dev server with the MSW mock API (`--mode mock`)  |
| `npm run build`     | Type-check (`tsc -b`) and build to `dist/`             |
| `npm run preview`   | Serve the production build locally (same proxy as dev) |
| `npm run lint`      | ESLint                                                 |
| `npm run typecheck` | `tsc -b`                                               |
| `npm test`          | Vitest in watch mode (CI runs `npm test -- --run`)     |
| `npm run format`    | Prettier                                               |

## Project layout

```
src/
  api/          typed fetch client, endpoint functions and TanStack Query hooks (mirrors docs/API.md)
  charts/       Recharts components, each with an accessible table view
  components/   layout, cards, badges, KPI tiles, upload form, tables, loading/empty/error states
  hooks/        useDebouncedValue
  lib/          formatting, CSV export, status colors/labels, loans URL <-> query mapping
  mocks/        MSW handlers and deterministic, fictional Texas fixtures
  pages/        route components (+ *.test.tsx)
  test/         Vitest setup and a render helper that mounts the real route tree
```

## API contract

`src/api/types.ts` mirrors [`docs/API.md`](../docs/API.md) field for field. The API is the source of
truth: when the contract changes, update `docs/API.md`, `types.ts` and the MSW handlers in the same
PR. Errors are RFC 9457 problem details; `ApiError` carries the status and the parsed problem, and
the UI shows its `detail` (or validation `errors`) to the user.

## Design notes

- **Status colors** form a fixed severity scale: Compliant (blue, calm), Expiring soon (amber,
  warning), Underinsured (orange), Lapsed (crimson, severe), Missing (purple, most severe). The set
  was checked with a palette validator for color-vision-deficiency separation. Status is always shown
  with an icon and a text label as well, never color alone.
- **Charts** have one axis and recessive grid lines. Values appear as direct labels or in tooltips,
  and every chart has a **Table** toggle that shows the same numbers as an HTML table. Animations
  are off when the OS asks for reduced motion.
- **Accessibility**: skip link, landmark navigation, `aria-sort` on sortable headers, `aria-pressed`
  on filter chips, labelled form controls, `role="alert"` on errors, and visible focus styles.
- **CSV export** of the error report runs in the browser. It pages through
  `/api/imports/{id}/errors` with the maximum page size, quotes fields per RFC 4180, and prefixes
  values that start with `= + - @` so a spreadsheet cannot run them as formulas.

## Testing

```bash
npm test -- --run
```

Tests mount the real route tree against the MSW handlers, so they exercise the fetch client, query
hooks, URL handling and rendering together. They cover: each page's loading, empty and error states;
the loans filters, sorting and debounced search updating both the URL and the API query; upload
success and a `400` problem-details response; client-side extension validation; the CSV export; and
the formatting helpers.

## Docker

```bash
docker build -t loan-tracker-web .
docker run -p 8081:80 --network <compose-network> loan-tracker-web
```

The image builds with Node 22 and serves `dist/` from `nginx:alpine`. `nginx.conf` proxies `/api` and
`/health` to `http://api:8080`, so the API service must be named `api` on the same network. It also
allows uploads up to 200 MB, caches hashed assets for a year, and falls back to `index.html` for
client-side routes.

## Screenshots

Taken in mock mode (`npm run dev:mock`):
[dashboard](../docs/screenshots/dashboard.png) ·
[mobile dashboard](../docs/screenshots/dashboard-mobile.png) ·
[loans](../docs/screenshots/loans.png) ·
[loan detail](../docs/screenshots/loan-detail.png) ·
[imports](../docs/screenshots/imports.png) ·
[import detail](../docs/screenshots/import-detail.png)
