# HTTP API contract

Base path `/api`. JSON uses camelCase; enums are strings (`"Lapsed"`). Dates are `yyyy-MM-dd`,
timestamps ISO-8601 UTC. Errors are RFC 9457 problem details. The live OpenAPI document is served at
`/openapi/v1.json` and an interactive reference at `/scalar`.

The frontend and the API are built against this file. Change it in the same PR as the code.

## Shared types

```ts
type CoverageStatus = "Compliant" | "ExpiringSoon" | "Underinsured" | "Lapsed" | "Missing";
type LpiStage = "None" | "FirstNotice" | "SecondNotice" | "ForcePlace";
type ImportStatus = "Pending" | "Processing" | "Completed" | "CompletedWithErrors" | "Failed" | "Duplicate";
type FileFormat = "Csv" | "Json" | "Xml";
type CoverageType = "Hazard" | "Flood" | "Wind";

interface Paged<T> { items: T[]; page: number; pageSize: number; totalCount: number; }

interface StatusCounts { compliant: number; expiringSoon: number; underinsured: number; lapsed: number; missing: number; }

interface ImportBatch {
  id: number; lenderCode: string; lenderName: string; fileName: string; format: FileFormat; status: ImportStatus;
  receivedAt: string; completedAt: string | null;
  totalRows: number; acceptedRows: number; rejectedRows: number;
  insertedLoans: number;        // accepted loans that did not exist yet
  updatedLoans: number;         // existing loans whose data, policy set or coverage outcome changed
  unchangedLoans: number;       // existing loans identical to what was stored: not rewritten
                                // (insertedLoans + updatedLoans + unchangedLoans = acceptedRows when not Failed)
  durationMs: number;
  rowsPerSecond: number;        // totalRows / (durationMs / 1000), 0 when durationMs is 0
  errorRate: number;            // rejectedRows / totalRows, 0..1
  errorsByCode: Record<string, number>;
  failureReason: string | null;
  duplicateOfBatchId: number | null; // set when status is "Duplicate": the batch that first imported these bytes
}

interface LoanSummary {
  id: number; lenderCode: string; loanNumber: string; borrowerName: string;
  propertyCity: string; propertyState: string; principalBalance: number; floodZone: string | null;
  status: CoverageStatus; lpiStage: LpiStage; reason: string | null;
  coverageEndsOn: string | null; daysUntilExpiration: number | null; // relative to "today" on the server
  lapsedSince: string | null; daysLapsed: number | null;
}
```

## Endpoints

### `GET /health`
`200 { "status": "ok", "database": "ok" }`; `503 { "status": "unhealthy", "database": "unreachable" }`
when PostgreSQL cannot be reached.

### `GET /api/dashboard/summary`
```ts
{
  asOf: string;                       // evaluation date
  totalLoans: number;
  totalPrincipal: number;
  principalAtRisk: number;            // principal of loans not Compliant
  byStatus: StatusCounts;
  byLpiStage: { firstNotice: number; secondNotice: number; forcePlace: number };
  expiring: { within30: number; within60: number; within90: number }; // in-force required coverage ending within N days
  byLender: { lenderCode: string; lenderName: string; totalLoans: number; needsAttention: number; byStatus: StatusCounts }[];
  recentImports: ImportBatch[];       // newest 5
}
```

### `GET /api/loans`
Query: `status` (repeatable), `lpiStage`, `lender` (code), `search` (loan number prefix or borrower name
contains, case-insensitive), `sort` (`daysLapsed` | `coverageEndsOn` | `principalBalance` | `loanNumber`,
prefix `-` for descending, default `-daysLapsed` then `coverageEndsOn`), `page` (1-based, default 1),
`pageSize` (default 25, max 200). Returns `Paged<LoanSummary>`. An unknown `status`/`lpiStage`/`sort` value
or an out-of-range `page`/`pageSize` is a `400` validation problem (same paging rules for every paged endpoint).

### `GET /api/loans/{id}`
`LoanSummary` plus:
```ts
{
  propertyStreet: string; propertyZip: string; loanType: string;
  originalBalance: number; originationDate: string; maturityDate: string;
  lenderName: string; updatedAt: string; lastImportBatchId: number | null;
  policies: { id: number; coverageType: CoverageType; carrier: string; policyNumber: string; coverageAmount: number;
              effectiveDate: string; expirationDate: string; cancellationDate: string | null; inForce: boolean }[];
  findings: { coverageType: CoverageType; status: CoverageStatus; reason: string;
              coverageEndDate: string | null; daysUntilExpiration: number | null; daysLapsed: number | null }[];
}
```
`404` if not found.

### `GET /api/lenders`
`{ code: string; name: string; format: FileFormat; loanCount: number }[]`.

### `POST /api/imports`
`multipart/form-data` with `file` (≤ 200 MB) and `lenderCode`. Processes synchronously and returns
`201 ImportBatch` with `Location: /api/imports/{id}`.
- `400` unknown lender, empty file, or file extension not matching the lender's format.
- `200 ImportBatch` with `status: "Duplicate"` when the same bytes were already imported for that lender.
  The re-send is recorded as its own batch (so the history shows it) and `duplicateOfBatchId` points at the
  original batch; nothing is re-applied. A `Failed` batch does not count, so a failed file can be re-sent.
- A file that cannot be parsed at all still returns `201` with `status: "Failed"` and `failureReason`.
- A loan counts as `unchanged` when every stored field, its policy set and its coverage outcome (status,
  LPI stage, reason, end/lapse dates) match; `coverageEvaluatedOn`, `updatedAt` and `lastImportBatchId`
  then keep their values (so `lastImportBatchId` is the batch that last *changed* the loan). Reasons are
  date-relative ("ends in 18 days"), so expiring and lapsed loans usually count as updated on a later day.
- Loans are written in chunks, one transaction each, by parallel writers. A file that fails midway
  (`Failed`) can leave some chunks applied; re-sending the corrected file converges to the same state.

### `GET /api/imports?page=&pageSize=`
`Paged<ImportBatch>`, newest first.

### `GET /api/imports/{id}`
`ImportBatch` or `404`.

### `GET /api/imports/{id}/errors?code=&page=&pageSize=`
`Paged<{ rowNumber: number; loanNumber: string | null; field: string | null; code: string; message: string; rawValue: string | null }>` ordered by row number.

### `POST /api/coverage/reevaluate`
Re-runs coverage evaluation for all loans as of today (also runs daily in the background).
`200 { evaluated: number; changed: number; durationMs: number }`.
