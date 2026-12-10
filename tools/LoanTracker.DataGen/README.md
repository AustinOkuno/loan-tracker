# LoanTracker.DataGen

Generates realistic, deterministic lender files (ACB CSV, HCFCU JSON, GCS XML; layouts in
[`docs/DATA_FORMATS.md`](../../docs/DATA_FORMATS.md)) with a known set of injected defects and a
ground-truth manifest, for ingestion tests, demos and the M3 benchmark.

## Usage

```bash
dotnet run -c Release --project tools/LoanTracker.DataGen -- \
  --lender all --rows 100000 --error-rate 0.03 --seed 42 --as-of 2026-12-01 --out ./artifacts/data [--messy]
```

| Option | Default | Meaning |
|---|---|---|
| `--lender ACB\|HCFCU\|GCS\|all` | `all` | Which lender file(s) to write |
| `--rows N` | `1000` | Data records per file |
| `--error-rate R` | `0.03` | Fraction of rows that get exactly one defect (exactly `round(N×R)` rows) |
| `--seed N` | `42` | Same options and seed → byte-identical output |
| `--as-of yyyy-MM-dd` | today | File/snapshot date; statuses and `FUTURE_DATE` are relative to it |
| `--out DIR` | `./artifacts/data` | Output directory (`artifacts/` is gitignored) |
| `--messy` | off | Noise that must still validate (see below) |

It prints one line per file with row count, defects, size, elapsed time and rows/sec.

## Output (per lender)

| File | Content |
|---|---|
| `ACB_portfolio_20261201.csv` / `HCFCU_loans_2026-12-01.json` / `GCS_PORTFOLIO_20261201.xml` | The lender file |
| `<file>.truth.json` | Run parameters, summary counts (`acceptedRows`, `rejectedRows`, `defectsByCode`, `statusCounts`, `lpiStageCounts`) and every injected defect: `rowNumber`, `loanNumber`, `code`, `field` (canonical, `Policies[i].X` 0-based), `rawValue`, and `duplicateOfRow` for `DUPLICATE_LOAN` |
| `<file>.truth-loans.csv` | One line per row: `rowNumber,loanNumber,accepted,status,lpiStage,lapsedSince` |

Statuses come from the real domain `CoverageEvaluator` on `--as-of`, so the truth cannot disagree with
the rules. `statusCounts` covers accepted rows only.

**Matching rule:** each defect row must be rejected with exactly one error with the same row number and
code (and field); every other row must be accepted.

## What is generated

- **Loans:** Texas cities with real ZIPs (coastal cities such as Corpus Christi, Galveston, Port Aransas
  get A/AE/V/VE zones far more often), balances by loan type (Jumbo ≥ $770k, HELOC lines up to $175k,
  HELOC draws may exceed the line), origination 1995 to as-of, 15/30-year terms, amortized principal.
  Names come from Bogus (en, es_MX, vi locales) with per-lender seeds. All carriers are fictional.
- **Insurance:** one-year policy terms, coverage at or above principal when compliant. Target mix:
  ~78% compliant, ~8% expiring within 30 days, ~6% lapsed 1-120 days (all LPI stages), ~3%
  underinsured, ~3% missing flood in a flood zone, ~2% missing hazard (none or future-dated only).
  JSON/XML also carry renewals already on file, carrier switches with cancellations, prior-term
  history and windstorm policies on the coast. The ACB CSV has one hazard and one flood slot, so
  it carries only cancellations.
- **Defects** (one per chosen row, chosen by selection sampling): `REQUIRED`, `INVALID_DATE`,
  `INVALID_AMOUNT`, `NON_POSITIVE_AMOUNT`, `INVALID_STATE`, `INVALID_ZIP`, `UNKNOWN_CODE`,
  `DATE_ORDER`, `BALANCE_EXCEEDS_ORIGINAL`, `DUPLICATE_LOAN`, `POLICY_INCOMPLETE`, `FUTURE_DATE`,
  `TOO_LONG`. Each is built to trip exactly one documented rule (for example, a future origination moves
  maturity too so `DATE_ORDER` cannot also fire). `MALFORMED_RECORD` is structural and not injected.
- **`--messy`:** padded text, lower-case states and codes, ZIP+4, unpadded `M/d/yyyy` dates and
  `"$1,234.50"` / `1,234.50` / `" 1234.50 "` amounts (ACB only; JSON/XML amounts stay numeric).

`GeneratorOptions.ChangeRate` (used by `tools/LoanTracker.Bench`, no CLI flag) lowers the principal of
that share of loans by one payment (×0.995) from a separate seed stream, simulating the next day's
snapshot; everything else stays identical and the truth files stay exact.

Seeds are derived per lender and purpose (loans, names, format, noise, defects), so changing
`--error-rate` or `--messy` does not change the underlying loans.

## Design

`Generation/` is pure: `LoanFaker` (typed `Loan` + scenario) → `RecordFormatter` (lender strings +
noise) → `DefectInjector` (mutates one field). `Writers/` only lay strings out, streaming
(`StreamWriter`, `Utf8JsonWriter` flushed in chunks, `XmlWriter`). `GenerationRunner` wires them to files.
Memory is flat: peak RSS about 205 MB at 100k rows and 230 MB at 1M rows per lender.

## Tests

`tests/LoanTracker.UnitTests/DataGen/` covers determinism, status mix on 10k rows, defect rate,
truth-manifest consistency, writer layouts, CLI parsing and 100k-row streaming. `ReferenceValidator`
is an independent implementation of the documented rules that proves every defect yields exactly its
one error and every clean (or messy) row yields none.
