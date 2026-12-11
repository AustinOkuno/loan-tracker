import { readFileSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { expect, type APIRequestContext } from '@playwright/test';

/** Subset of `ImportBatch` from docs/API.md that the tests read. */
export interface ImportBatch {
  id: number;
  lenderCode: string;
  fileName: string;
  status: 'Pending' | 'Processing' | 'Completed' | 'CompletedWithErrors' | 'Failed' | 'Duplicate';
  totalRows: number;
  acceptedRows: number;
  rejectedRows: number;
  errorsByCode: Record<string, number>;
  duplicateOfBatchId: number | null;
}

export interface Paged<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
}

export interface DashboardSummary {
  totalLoans: number;
  byLpiStage: { firstNotice: number; secondNotice: number; forcePlace: number };
}

export const SAMPLES_DIR = path.resolve(
  path.dirname(fileURLToPath(import.meta.url)),
  '..',
  '..',
  'samples',
);

export const ACB_SAMPLE = 'ACB_portfolio_20261201.csv';

/** The ACB sample has 12 data rows; how many are rejected depends on "today" (e.g. FUTURE_DATE). */
export const ACB_SAMPLE_ROWS = 12;

/**
 * Error codes in the ACB sample that do not depend on the date the test runs, so they can be
 * asserted exactly: row 5's ZIP "7820", row 8 repeating loan ACB-0000002, row 10 truncated.
 */
export const ACB_STABLE_ERRORS = { INVALID_ZIP: 1, DUPLICATE_LOAN: 1, MALFORMED_RECORD: 1 };

export const formatNumber = (n: number) => new Intl.NumberFormat('en-US').format(n);

export function readSample(name: string): Buffer {
  return readFileSync(path.join(SAMPLES_DIR, name));
}

/**
 * The ACB sample with a run-specific (still valid) principal balance on its first, accepted row.
 * The API rejects byte-identical re-sends as duplicates, so a fresh variant keeps the upload tests
 * repeatable against a long-lived stack, while every validation error in the file stays the same.
 */
export function uniqueAcbSample(): Buffer {
  const original = readSample(ACB_SAMPLE).toString('utf8');
  // 100,000.00 to 189,999.99: below the original balance and the hazard coverage, so still Compliant.
  const balance = (100_000 + (Date.now() % 9_000_000) / 100).toFixed(2);
  const variant = original.replace('"$198,431.22"', `"${balance}"`);
  expect(variant, 'sample row ACB-0000001 changed; update uniqueAcbSample').not.toBe(original);
  return Buffer.from(variant, 'utf8');
}

/** POSTs a lender file like the upload form does. */
export async function uploadFile(
  request: APIRequestContext,
  lenderCode: string,
  name: string,
  buffer: Buffer,
): Promise<{ status: number; batch: ImportBatch }> {
  const response = await request.post('/api/imports', {
    multipart: { lenderCode, file: { name, mimeType: 'application/octet-stream', buffer } },
  });
  expect([200, 201], await response.text()).toContain(response.status());
  return { status: response.status(), batch: (await response.json()) as ImportBatch };
}
