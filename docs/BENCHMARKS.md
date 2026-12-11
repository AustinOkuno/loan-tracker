# Benchmarks

`tools/LoanTracker.Bench` measures the ingestion engine and the import pipeline on files written by
`tools/LoanTracker.DataGen`, so every number here can be reproduced from a seed.

## What is measured

| Measurement | How |
|---|---|
| **Parse + validate** | `LoanFileReader` over the generated file (stream → parse → map → validate), no database. Rows/s and MB/s. |
| **End-to-end import** | `ImportService.ImportAsync` against a real PostgreSQL 16: SHA-256 de-duplication, parse, validate, coverage evaluation, bulk write, batch statistics. Three scenarios per format, each starting from empty tables: **first import**; **re-import, unchanged** (the same content in a file with different bytes, so the duplicate check does not short-circuit it); **re-import, changed loans** (DataGen `ChangeRate` 5%: those loans' principal drops by one payment, as in the next day's file). |
| **Coverage re-evaluation** | `CoverageReevaluationService.ReevaluateAllAsync` (the daily job) 30 days after the import date, so a realistic share of statuses change. Loans/s. |
| **Validation accuracy** | Every error the real engine reports is matched against DataGen's ground truth by (row, code, field): precision and recall per error code and overall, rows wrongly accepted/rejected, and agreement of the coverage status and LPI stage with the generator's intended values. Clean and `--messy` files of every format. After the first import, the coverage status **stored in PostgreSQL** is also compared with the truth loan by loan. |

Files: ACB CSV (fixed policy slots, 1-2 policies per loan), HCFCU JSON and GCS XML (nested policies with
renewals, history and windstorm, ~2-3 per loan). 3% of rows carry exactly one injected defect. The
reported time is the **median** of the measured runs after warm-up runs; the JSON output keeps every run.

## Reproduce

```bash
# Quick (default: 20k rows per format, 3 runs + 1 warm-up; ~2 min). Needs Docker for the throwaway
# postgres:16-alpine container, or pass an existing database whose tables may be wiped:
dotnet run -c Release --project tools/LoanTracker.Bench

# The numbers below
dotnet run -c Release --project tools/LoanTracker.Bench -- --rows 100000 --runs 3 --warmup 1

# Options: --formats csv,json,xml  --seed 42  --error-rate 0.03  --change-rate 0.05  --skip-db
#          --db "<connection string>" --reset-db  (or env LOANTRACKER_BENCH_DB; tables are TRUNCATED)
#          --out bench-results  --docs docs/BENCHMARKS.md | none
```

Each run writes `bench-results/<date>.json` (settings, machine, every run's timings) and replaces the
results section below. `bench-results/2026-12-10-before.json` is the same benchmark on the code before
the import optimizations.

## Before → after (100k rows per file, same machine)

| Scenario | CSV before | CSV after | JSON before | JSON after | XML before | XML after |
|---|---:|---:|---:|---:|---:|---:|
| First import (rows/s) | 9,611 | **26,025** | 8,614 | **22,359** | 8,238 | **23,275** |
| Re-import, unchanged (rows/s) | 9,190 | **71,927** | 8,464 | **48,854** | 8,479 | **62,186** |
| Re-import, 5% changed (rows/s) | 9,239 | **54,641** | 7,728 | **44,891** | 8,447 | **50,672** |
| Parse + validate only (rows/s) | 196,563 | 181,731 | 108,433 | 105,396 | 88,599 | 108,292 |

First import: **2.7x** (CSV), 2.6x (JSON), 2.8x (XML). Unchanged re-import: **7.8x** (CSV), 5.8x, 7.3x.
Parse-only CSV/JSON numbers are the same code (differences are run-to-run noise); XML parse is faster
because local files are now read with a synchronous `XmlReader`. Before, a re-import rewrote every
loan (97,000 "updated", policies deleted and re-inserted); after, the unchanged re-import reports
97,000 unchanged and writes no loan or policy rows.

What changed, and what each step bought (first import of 100k CSV rows, measured one at a time; the
sandbox is noisy, ±10%):

| Change | Effect |
|---|---|
| Overlap parsing and writing: bounded `Channel`, producer parses/validates/maps, writers upsert | Parser no longer waits on the database (it waited ~70% of the time with one writer) |
| 3 writer connections, 5k-row chunks (one stage COPY + one upsert + one policy COPY each) | 1 → 2 → 3 writers: ~9.5k → 15k → 21k rows/s; 4 writers: no gain (4 cores shared with PostgreSQL). 20k chunks were slower (idle writers at the end of the file); 2k chunks paid more round-trips |
| Skip unchanged loans: `ON CONFLICT DO UPDATE … WHERE (row) IS DISTINCT FROM (excluded row)`, plus a read-only `DELETE FROM stage USING loans` pre-filter (ON CONFLICT locks every conflicting row even when the WHERE skips it) | Unchanged re-import: ~9k → ~43k rows/s with one writer; database time for an all-unchanged 100k file ~2.3 s → ~0.6 s |
| `loans.policy_set_hash` (SHA-256 of the canonically ordered policy set) | Policy changes are detected without reading `insurance_policies`; only new/changed loans get their policies replaced |
| Drop the FK + index on `loans.last_import_batch_id` (provenance column) | ~12% of single-writer first-import time (per-row RI check) |
| Loan-number search: trigram GIN → btree `upper(loan_number) text_pattern_ops` | ~10% with one writer, within noise with three; kept because it also serves 1-2 character prefixes, which trigrams cannot |
| XML read with a synchronous `XmlReader` for local streams (uploads are spooled to a temp file) | XML parse ~90k → ~123k rows/s |
| `synchronous_commit = off` per chunk | No measurable gain (only ~20 commits per 100k rows); not adopted |
| Larger GIN pending list (`gin_pending_list_limit` 32 MB) | No measurable gain; not adopted |

Not changed, on purpose: the foreign keys `loans.lender_id` and `insurance_policies.loan_id`. Their
per-row checks are the largest remaining cost of a first import (dropping the policy FK alone took the
policy COPY from ~2.4 s to ~0.5 s with one writer) but they protect the data model itself.

Coverage re-evaluation (unchanged code, EF Core keyset pages of 1,000 with tracked entities) runs at
~10-12k loans/s, now the slowest step per loan; see the follow-ups in `docs/LESSONS.md`.

## Latest results

<!-- bench:results:start -->
Run 2026-12-10 · 100,000 rows/file, formats csv,json,xml, 3 runs + 1 warm-up, seed 42, error rate 3 %, change rate 5 % · 4 logical CPUs (Intel(R) Xeon(R) Processor @ 2.10GHz), 15.7 GB RAM, Ubuntu 24.04.5 LTS, .NET 10.0.15, PostgreSQL 16.16 (Testcontainers postgres:16-alpine, default settings).

**Parse + map + validate** (no database, median)

| Format | Rows | File MB | Median ms | Rows/s | MB/s |
|---|---:|---:|---:|---:|---:|
| CSV | 100,000 | 19.0 | 550 | **181,731** | 34.5 |
| JSON | 100,000 | 60.8 | 949 | **105,396** | 64.1 |
| XML | 100,000 | 62.9 | 923 | **108,292** | 68.1 |

**End-to-end import** (`ImportService`: hash, parse, validate, evaluate coverage, write to PostgreSQL; median)

| Format | Scenario | Rows | Median ms | Rows/s | Inserted | Updated | Unchanged | Rejected |
|---|---|---:|---:|---:|---:|---:|---:|---:|
| CSV | first import (empty DB) | 100,000 | 3,842 | **26,025** | 97,000 | 0 | 0 | 3,000 |
| CSV | re-import, unchanged | 100,000 | 1,390 | **71,927** | 0 | 0 | 97,000 | 3,000 |
| CSV | re-import, changed loans | 100,000 | 1,830 | **54,641** | 0 | 4,852 | 92,148 | 3,000 |
| JSON | first import (empty DB) | 100,000 | 4,472 | **22,359** | 97,000 | 0 | 0 | 3,000 |
| JSON | re-import, unchanged | 100,000 | 2,047 | **48,854** | 0 | 0 | 97,000 | 3,000 |
| JSON | re-import, changed loans | 100,000 | 2,228 | **44,891** | 0 | 4,917 | 92,083 | 3,000 |
| XML | first import (empty DB) | 100,000 | 4,297 | **23,275** | 97,000 | 0 | 0 | 3,000 |
| XML | re-import, unchanged | 100,000 | 1,608 | **62,186** | 0 | 0 | 97,000 | 3,000 |
| XML | re-import, changed loans | 100,000 | 1,973 | **50,672** | 0 | 4,828 | 92,172 | 3,000 |

**Coverage re-evaluation** (daily job, 30 days after the import date; median)

| Format | Loans | Changed | Median ms | Loans/s |
|---|---:|---:|---:|---:|
| CSV | 97,000 | 21,995 | 8,220 | **11,801** |
| JSON | 97,000 | 32,407 | 9,992 | **9,708** |
| XML | 97,000 | 32,468 | 10,141 | **9,565** |

**Validation accuracy** vs. generator ground truth (600,000 rows: clean + messy files of every format)

| Error code | Injected | Detected | False alarms | Missed | Precision | Recall |
|---|---:|---:|---:|---:|---:|---:|
| `BALANCE_EXCEEDS_ORIGINAL` | 1,374 | 1,374 | 0 | 0 | 100.00 % | 100.00 % |
| `DATE_ORDER` | 1,380 | 1,380 | 0 | 0 | 100.00 % | 100.00 % |
| `DUPLICATE_LOAN` | 1,364 | 1,364 | 0 | 0 | 100.00 % | 100.00 % |
| `FUTURE_DATE` | 1,432 | 1,432 | 0 | 0 | 100.00 % | 100.00 % |
| `INVALID_AMOUNT` | 1,354 | 1,354 | 0 | 0 | 100.00 % | 100.00 % |
| `INVALID_DATE` | 1,418 | 1,418 | 0 | 0 | 100.00 % | 100.00 % |
| `INVALID_STATE` | 1,382 | 1,382 | 0 | 0 | 100.00 % | 100.00 % |
| `INVALID_ZIP` | 1,422 | 1,422 | 0 | 0 | 100.00 % | 100.00 % |
| `NON_POSITIVE_AMOUNT` | 1,378 | 1,378 | 0 | 0 | 100.00 % | 100.00 % |
| `POLICY_INCOMPLETE` | 1,350 | 1,350 | 0 | 0 | 100.00 % | 100.00 % |
| `REQUIRED` | 1,404 | 1,404 | 0 | 0 | 100.00 % | 100.00 % |
| `TOO_LONG` | 1,398 | 1,398 | 0 | 0 | 100.00 % | 100.00 % |
| `UNKNOWN_CODE` | 1,344 | 1,344 | 0 | 0 | 100.00 % | 100.00 % |
| **overall** | 18,000 | 18,000 | 0 | 0 | 100.00 % | 100.00 % |

Row outcome (accepted vs. rejected) mismatches: 0. Coverage status agreement: 582,000/582,000 (100.00 %); LPI stage agreement: 582,000/582,000 (100.00 %).
Stored in PostgreSQL after the first import: 291,000 loans for 291,000 expected; stored status agrees with the truth for 291,000 (100.00 %).
<!-- bench:results:end -->
