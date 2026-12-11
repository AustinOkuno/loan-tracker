import { delay, http, HttpResponse } from 'msw';
import type {
  CoverageStatus,
  ImportBatch,
  ImportError,
  LoanSummary,
  ProblemDetails,
} from '../api/types';
import sampleResults from '../demo/sampleResults.json';
import { buildSummary, importBatches, importErrors, lenders, loans, toSummary } from './fixtures';

const EXTENSIONS = { Csv: '.csv', Json: '.json', Xml: '.xml' } as const;

function intParam(url: URL, name: string, fallback: number, max = Number.MAX_SAFE_INTEGER): number {
  const value = Number(url.searchParams.get(name));
  return Number.isInteger(value) && value > 0 ? Math.min(value, max) : fallback;
}

function paginate<T>(items: T[], url: URL) {
  const page = intParam(url, 'page', 1);
  const pageSize = intParam(url, 'pageSize', 25, 200);
  return {
    items: items.slice((page - 1) * pageSize, page * pageSize),
    page,
    pageSize,
    totalCount: items.length,
  };
}

function problem(status: number, title: string, detail: string) {
  return HttpResponse.json<ProblemDetails>(
    { type: 'https://tools.ietf.org/html/rfc9110#section-15.5.1', title, status, detail },
    { status, headers: { 'Content-Type': 'application/problem+json' } },
  );
}

type SortKey = 'daysLapsed' | 'coverageEndsOn' | 'principalBalance' | 'loanNumber';
function compareBy(key: SortKey, desc: boolean) {
  return (a: LoanSummary, b: LoanSummary): number => {
    const x = a[key];
    const y = b[key];
    // Nulls always sort last, whichever the direction.
    if (x === null && y === null) return 0;
    if (x === null) return 1;
    if (y === null) return -1;
    const result =
      typeof x === 'number' && typeof y === 'number' ? x - y : String(x).localeCompare(String(y));
    return desc ? -result : result;
  };
}

let nextBatchId = Math.max(...importBatches.map((b) => b.id)) + 1;

interface SampleResult {
  lenderCode: string;
  batch: Pick<
    ImportBatch,
    | 'totalRows'
    | 'acceptedRows'
    | 'rejectedRows'
    | 'insertedLoans'
    | 'updatedLoans'
    | 'unchangedLoans'
    | 'errorsByCode'
  > & { status: string };
  errors: ImportError[];
}

/** Like the API: a re-send is its own batch with zero counts, pointing at the original. */
function recordDuplicate(original: ImportBatch, fileName: string): ImportBatch {
  const now = new Date().toISOString();
  const duplicate: ImportBatch = {
    ...original,
    id: nextBatchId++,
    fileName,
    status: 'Duplicate',
    receivedAt: now,
    completedAt: now,
    totalRows: 0,
    acceptedRows: 0,
    rejectedRows: 0,
    insertedLoans: 0,
    updatedLoans: 0,
    unchangedLoans: 0,
    durationMs: 0,
    rowsPerSecond: 0,
    errorRate: 0,
    errorsByCode: {},
    failureReason: null,
    duplicateOfBatchId: original.id,
  };
  importBatches.push(duplicate);
  importErrors.set(duplicate.id, []);
  return duplicate;
}

export const handlers = [
  http.get('*/health', () => HttpResponse.json({ status: 'ok', database: 'ok' })),

  http.get('*/api/dashboard/summary', async () => {
    await delay();
    return HttpResponse.json(buildSummary());
  }),

  http.get('*/api/lenders', () =>
    HttpResponse.json(
      lenders.map((l) => ({
        ...l,
        loanCount: loans.filter((loan) => loan.lenderCode === l.code).length,
      })),
    ),
  ),

  http.get('*/api/loans', async ({ request }) => {
    await delay();
    const url = new URL(request.url);
    const statuses = url.searchParams.getAll('status') as CoverageStatus[];
    const lpiStage = url.searchParams.get('lpiStage');
    const lender = url.searchParams.get('lender');
    const search = url.searchParams.get('search')?.trim().toLowerCase();
    const sort = url.searchParams.get('sort') ?? '-daysLapsed';

    let items = loans.map(toSummary);
    if (statuses.length > 0) items = items.filter((l) => statuses.includes(l.status));
    if (lpiStage) items = items.filter((l) => l.lpiStage === lpiStage);
    if (lender) items = items.filter((l) => l.lenderCode === lender);
    if (search)
      items = items.filter(
        (l) =>
          l.loanNumber.toLowerCase().startsWith(search) ||
          l.borrowerName.toLowerCase().includes(search),
      );

    const desc = sort.startsWith('-');
    const key = sort.replace(/^-/, '') as SortKey;
    const primary = compareBy(key, desc);
    const secondary = compareBy('coverageEndsOn', false);
    items.sort((a, b) => primary(a, b) || secondary(a, b) || a.id - b.id);

    return HttpResponse.json(paginate(items, url));
  }),

  http.get('*/api/loans/:id', async ({ params }) => {
    await delay();
    const loan = loans.find((l) => l.id === Number(params.id));
    return loan
      ? HttpResponse.json(loan)
      : problem(404, 'Not Found', `Loan ${String(params.id)} was not found.`);
  }),

  http.get('*/api/imports', async ({ request }) => {
    await delay();
    const sorted = [...importBatches].sort((a, b) => b.receivedAt.localeCompare(a.receivedAt));
    return HttpResponse.json(paginate(sorted, new URL(request.url)));
  }),

  http.get('*/api/imports/:id', async ({ params }) => {
    await delay();
    const found = importBatches.find((b) => b.id === Number(params.id));
    return found
      ? HttpResponse.json(found)
      : problem(404, 'Not Found', `Import ${String(params.id)} was not found.`);
  }),

  http.get('*/api/imports/:id/errors', async ({ params, request }) => {
    await delay();
    const id = Number(params.id);
    if (!importBatches.some((b) => b.id === id))
      return problem(404, 'Not Found', `Import ${String(params.id)} was not found.`);
    const url = new URL(request.url);
    const code = url.searchParams.get('code');
    const all = importErrors.get(id) ?? [];
    return HttpResponse.json(paginate(code ? all.filter((e) => e.code === code) : all, url));
  }),

  http.post('*/api/imports', async ({ request }) => {
    await delay(600);
    const form = await request.formData();
    const lenderCode = form.get('lenderCode');
    const code = typeof lenderCode === 'string' ? lenderCode : '';
    const file = form.get('file');
    const lender = lenders.find((l) => l.code === code);
    if (!lender) return problem(400, 'Unknown lender', `Lender '${code}' is not configured.`);
    // Not `instanceof File`: under jsdom the request's File comes from a different realm.
    if (file === null || typeof file === 'string' || file.size === 0)
      return problem(400, 'Empty file', 'The uploaded file is empty.');
    const expected = EXTENSIONS[lender.format];
    if (!file.name.toLowerCase().endsWith(expected))
      return problem(
        400,
        'File format mismatch',
        `${lender.code} sends ${lender.format} files; expected a ${expected} file but got '${file.name}'.`,
      );

    // Demo hook: a file whose name contains "duplicate" behaves like a byte-identical re-send.
    if (file.name.toLowerCase().includes('duplicate')) {
      const original = importBatches.find(
        (b) => b.lenderCode === lender.code && b.status !== 'Failed',
      )!;
      return HttpResponse.json(recordDuplicate(original, file.name), { status: 200 });
    }

    // The repo's golden sample files return what the real .NET engine reported for them.
    const sample = (sampleResults as Record<string, SampleResult | undefined>)[file.name];
    if (sample?.lenderCode === lender.code) {
      const previous = importBatches.find(
        (b) => b.fileName === file.name && b.status !== 'Duplicate',
      );
      if (previous) return HttpResponse.json(recordDuplicate(previous, file.name), { status: 200 });
      // Roughly the real engine's per-row cost; a 12-row file is dominated by fixed overhead.
      const durationMs = 4 + Math.ceil(sample.batch.totalRows / 24);
      const now = new Date();
      const created: ImportBatch = {
        id: nextBatchId++,
        lenderCode: lender.code,
        lenderName: lender.name,
        fileName: file.name,
        format: lender.format,
        ...sample.batch,
        status: sample.batch.status as ImportBatch['status'],
        receivedAt: new Date(now.getTime() - durationMs).toISOString(),
        completedAt: now.toISOString(),
        durationMs,
        rowsPerSecond: Math.round(sample.batch.totalRows / (durationMs / 1000)),
        errorRate:
          sample.batch.totalRows > 0 ? sample.batch.rejectedRows / sample.batch.totalRows : 0,
        failureReason: null,
        duplicateOfBatchId: null,
      };
      importBatches.push(created);
      importErrors.set(created.id, sample.errors);
      return HttpResponse.json(created, {
        status: 201,
        headers: { Location: `/api/imports/${created.id}` },
      });
    }

    const text = await file.text();
    const totalRows =
      lender.format === 'Csv'
        ? Math.max(text.split(/\r?\n/).filter((line) => line.trim() !== '').length - 1, 0)
        : (text.match(lender.format === 'Json' ? /"loanId"/g : /<Loan[\s>]/g) ?? []).length;
    const rejectedRows = Math.floor(totalRows * 0.02);
    const durationMs = Math.max(35, Math.round(totalRows / 28));
    const errors: ImportError[] = Array.from({ length: rejectedRows }, (_, i) => ({
      rowNumber: (i + 1) * 37,
      loanNumber: `${lender.code}-${String((i + 1) * 37).padStart(7, '0')}`,
      field: i % 2 === 0 ? 'PropertyZip' : 'Policies[0].ExpirationDate',
      code: i % 2 === 0 ? 'INVALID_ZIP' : 'INVALID_DATE',
      message:
        i % 2 === 0 ? "'7820' is not a 5-digit ZIP or ZIP+4" : "'2026-02-30' is not a valid date",
      rawValue: i % 2 === 0 ? '7820' : '2026-02-30',
    }));
    const errorsByCode = errors.reduce<Record<string, number>>((acc, e) => {
      acc[e.code] = (acc[e.code] ?? 0) + 1;
      return acc;
    }, {});
    const now = new Date();
    const created: ImportBatch = {
      id: nextBatchId++,
      lenderCode: lender.code,
      lenderName: lender.name,
      fileName: file.name,
      format: lender.format,
      status: totalRows === 0 ? 'Failed' : rejectedRows > 0 ? 'CompletedWithErrors' : 'Completed',
      receivedAt: new Date(now.getTime() - durationMs).toISOString(),
      completedAt: now.toISOString(),
      totalRows,
      acceptedRows: totalRows - rejectedRows,
      rejectedRows,
      insertedLoans: totalRows - rejectedRows,
      updatedLoans: 0,
      unchangedLoans: 0,
      durationMs,
      rowsPerSecond: Math.round(totalRows / (durationMs / 1000)),
      errorRate: totalRows > 0 ? rejectedRows / totalRows : 0,
      errorsByCode,
      failureReason: totalRows === 0 ? 'No loan records found in the file.' : null,
      duplicateOfBatchId: null,
    };
    importBatches.push(created);
    importErrors.set(created.id, errors);
    return HttpResponse.json(created, {
      status: 201,
      headers: { Location: `/api/imports/${created.id}` },
    });
  }),
];
