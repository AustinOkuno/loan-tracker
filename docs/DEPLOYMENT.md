# Deployment

Everything runs from three images and one database:

| Image | Built from | What it is |
|---|---|---|
| `loan-tracker-api` | `src/LoanTracker.Api/Dockerfile` (context: repo root) | ASP.NET Core API on port 8080, non-root (`app`, UID 1654), lender profiles in `/app/lenders`, healthcheck on `/health` |
| `loan-tracker-web` | `web/Dockerfile` (context: `web/`) | nginx serving the React build; proxies `/api` and `/health` to `http://api:8080` |
| `loan-tracker-seed` | `tools/LoanTracker.DataGen/Dockerfile` (context: repo root) | Optional demo seeder: generates lender files and drops them into the inbox |
| `postgres:16-alpine` | upstream | Database; the API applies EF Core migrations on startup (`Database__MigrateOnStartup=true`) |

## Local: docker compose

```bash
docker compose up -d --build --wait        # db, api, web; returns when all are healthy
open http://localhost:8080                 # dashboard (empty until something is imported)
open http://localhost:5080/scalar          # API reference

docker compose run --rm seed               # demo data: 2,000 rows per lender through the inbox
# or in one go, in the foreground:  docker compose --profile seed up --build

docker compose logs -f api                 # watch imports
docker compose down                        # stop (data kept in the pgdata volume)
docker compose down -v                     # stop and delete the database
```

| Service | Purpose | Notes |
|---|---|---|
| `db` | PostgreSQL 16 | `pg_isready` healthcheck, named volume `pgdata`, not published to the host |
| `inbox-init` | One-shot | Creates `./inbox/<LENDER>/{processed,failed}` and makes them writable for the non-root API and for you |
| `api` | API + background jobs | Waits for a healthy `db`; host port `API_PORT` (5080); mounts `./inbox` at `/data/inbox` |
| `web` | Dashboard | Waits for a healthy `api`; host port `WEB_PORT` (8080) |
| `seed` | Demo data (profile `seed`) | `SEED_ROWS` (2000), `SEED_ERROR_RATE` (0.03); same seed → same bytes, so a second run shows `Duplicate` batches |

Settings come from environment variables (`.env` next to `docker-compose.yml` is read automatically):
`POSTGRES_PASSWORD`, `WEB_PORT`, `API_PORT`, `TAG`, `SEED_ROWS`, `SEED_ERROR_RATE`. Any API setting can be
overridden with the ASP.NET Core `Section__Key` convention, e.g. `CoverageReevaluation__Interval=12:00:00`.

### Inbox folder (SFTP-style drop)

With `Inbox__Enabled=true` the API polls `Inbox__Path` (default `/data/inbox`) every `Inbox__PollInterval`
(default 5 s) for files in `<path>/<LENDERCODE>/` with that lender's extension (`.csv`, `.json`, `.xml`):

1. A file is imported once its size and modification time are unchanged across two polls, so a file
   still being uploaded is never read. Empty files and dot-files (`.name.part`) are ignored; senders
   should upload under a temporary dot-name and rename, as the seeder does.
2. It goes through the same `ImportService` as `POST /api/imports` (hashing, duplicate detection,
   validation, error report), so inbox imports appear in the import history and dashboard.
3. It is moved to `processed/` (Completed, CompletedWithErrors, Duplicate) or `failed/` (unreadable file
   or unexpected error, with a `.error.txt` next to it), prefixed with the UTC time:
   `ACB/processed/20261210T154833Z_ACB_portfolio_20261210.csv`.

```bash
cp samples/ACB_portfolio_20261201.csv inbox/ACB/   # imported within ~10 s
ls inbox/ACB/processed
```

**Why polling, not `FileSystemWatcher`:** inotify events do not cross bind mounts on Docker Desktop
(macOS/Windows), SMB/NFS shares do not deliver them reliably, the kernel drops events when its queue
overflows, and an event only says a file appeared, not that the sender finished writing it. Polling a
handful of folders every few seconds is cheap, works everywhere, and the same pass doubles as the
"is it still growing?" check.

In production the inbox would be the chroot of an SFTP server (e.g. `atmoz/sftp` or the host's
OpenSSH with `ChrootDirectory`), one login per lender mapped to its folder, with the API and SFTP
users sharing a group instead of the demo's world-writable folders.

## Testing the stack (Playwright)

The `e2e/` suite drives a real browser against whatever `E2E_BASE_URL` points at (default
`http://localhost:8080`). Its global setup waits for `/health` and imports the three sample files, so it
runs against a fresh or a long-lived stack.

```bash
docker compose up -d --build --wait
cd e2e && npm ci && npx playwright install --with-deps chromium
E2E_INBOX_DIR=../inbox npx playwright test     # E2E_INBOX_DIR enables the inbox test
npx playwright show-report
```

Without a Playwright browser download (locked-down machines), point it at an installed Chrome:
`PW_CHROME_PATH=/usr/bin/google-chrome npx playwright test`. CI (`e2e` job in
`.github/workflows/ci.yml`) builds the stack with `docker compose up --build --wait`, runs the suite, and
uploads the HTML report, traces and `docker compose logs` when something fails.

## A single small VM or home lab

The compose file is already a production-shaped deployment for one machine (2 vCPU / 2 GB RAM is
plenty for the demo; PostgreSQL is the main memory user).

1. Install Docker Engine and the compose plugin; clone the repo (or copy `docker-compose.yml` and pull
   prebuilt images from a registry by setting `image:` and `TAG`).
2. Create `.env` with a real `POSTGRES_PASSWORD` and `WEB_PORT=127.0.0.1:8080` and
   `API_PORT=127.0.0.1:5080` so only the reverse proxy is exposed.
3. `docker compose up -d --build --wait`. `restart: unless-stopped` brings everything back after a reboot.
4. Put TLS in front: Caddy (`reverse_proxy 127.0.0.1:8080`, automatic Let's Encrypt) or a Cloudflare
   Tunnel for a home lab without opening ports.
5. Back up the database: a nightly `docker compose exec -T db pg_dump -U loantracker -Fc loantracker >
   backup.dump` from cron, copied off the machine. Lender files are kept in `inbox/*/processed`.
6. Updates: `git pull && docker compose up -d --build --wait` (migrations run on API start).

## Cheap cloud options (notes, not set up)

**Azure Container Apps** (fits a Microsoft-stack shop):
- Push the `api` and `web` images to Azure Container Registry (`az acr build`).
- One Container Apps environment with two apps: `api` (internal ingress, port 8080, min replicas 1 so the
  inbox watcher and the daily re-evaluation job keep running) and `web` (external ingress, port 80; its
  nginx `proxy_pass` target becomes the API app's internal FQDN).
- Database: Azure Database for PostgreSQL Flexible Server, Burstable B1ms; connection string as a
  Container Apps secret referenced by `ConnectionStrings__LoanTracker`.
- Inbox: an Azure Files share mounted at `/data/inbox` (SMB, which is exactly why the watcher polls).
  Azure Storage's SFTP endpoint can sit on top for lenders.
- Health probes on `/health`; logs go to Log Analytics.

**Fly.io** (smallest bill for a demo):
- `fly launch` per image (`fly.toml` with `internal_port = 8080` for the API and a `[[http_service.checks]]`
  on `/health`), Fly Postgres or a free-tier Neon/Supabase database, and a Fly volume at `/data/inbox`.
- The web app reaches the API over Fly's private network (`api.internal:8080`).

In both cases keep the API at one replica unless the inbox moves to a queue: two watchers polling the
same share would race for the same file (the duplicate check would catch the second import, but the move
would fail). A blob-storage event → queue → worker design is the scale-out version.
