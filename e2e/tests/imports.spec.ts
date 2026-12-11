import { expect, test, type Page } from '@playwright/test';
import {
  ACB_SAMPLE,
  ACB_SAMPLE_ROWS,
  ACB_STABLE_ERRORS,
  formatNumber,
  uniqueAcbSample,
  type ImportBatch,
} from './support';

// One story: upload a file, read its error report, then re-send the same bytes.
test.describe.configure({ mode: 'serial' });

let file: Buffer;
let batch: ImportBatch;

test.beforeAll(() => {
  file = uniqueAcbSample();
});

async function uploadThroughUi(page: Page) {
  await page.goto('/imports');
  const form = page.getByTestId('upload-form');
  const lender = form.getByLabel('Lender');
  await expect(lender).toBeEnabled();
  await lender.selectOption('ACB');
  await form.getByLabel('Portfolio file').setInputFiles({
    name: ACB_SAMPLE,
    mimeType: 'text/csv',
    buffer: file,
  });

  const response = page.waitForResponse(
    (r) => r.request().method() === 'POST' && new URL(r.url()).pathname === '/api/imports',
  );
  await form.getByRole('button', { name: 'Upload and import' }).click();
  const r = await response;
  return { status: r.status(), batch: (await r.json()) as ImportBatch };
}

test('uploading the ACB sample shows CompletedWithErrors with error counts', async ({ page }) => {
  const upload = await uploadThroughUi(page);

  expect(upload.status).toBe(201);
  batch = upload.batch;
  expect(batch.status).toBe('CompletedWithErrors');
  expect(batch.totalRows).toBe(ACB_SAMPLE_ROWS);
  expect(batch.acceptedRows + batch.rejectedRows).toBe(ACB_SAMPLE_ROWS);
  expect(batch.errorsByCode).toMatchObject(ACB_STABLE_ERRORS);

  const result = page.getByTestId('import-result');
  await expect(result.locator('[data-import-status]')).toHaveAttribute(
    'data-import-status',
    'CompletedWithErrors',
  );
  await expect(result).toContainText('Completed with errors');
  await expect(result.getByTestId('stat-total-rows')).toHaveText(formatNumber(batch.totalRows));
  await expect(result.getByTestId('stat-accepted')).toHaveText(formatNumber(batch.acceptedRows));
  await expect(result.getByTestId('stat-rejected')).toHaveText(formatNumber(batch.rejectedRows));

  const byCode = result.getByTestId('errors-by-code').getByRole('listitem');
  await expect(byCode).toHaveCount(Object.keys(batch.errorsByCode).length);
  for (const [code, count] of Object.entries(batch.errorsByCode)) {
    await expect(byCode.filter({ hasText: code })).toContainText(formatNumber(count));
  }

  await result.getByRole('link', { name: 'Open error report' }).click();
  await expect(page).toHaveURL(new RegExp(`/imports/${String(batch.id)}$`));
});

test('the error report lists every rejected row and filters by code', async ({ page }) => {
  const totalErrors = Object.values(batch.errorsByCode).reduce((a, b) => a + b, 0);
  await page.goto(`/imports/${String(batch.id)}`);

  await expect(page.getByRole('heading', { level: 1, name: ACB_SAMPLE })).toBeVisible();
  const report = page.getByTestId('error-report');
  const rows = report.getByTestId('error-row');
  await expect(rows).toHaveCount(totalErrors);

  // Filter with the error code buttons...
  await page.getByRole('button', { name: /DUPLICATE_LOAN/ }).click();
  await expect(page).toHaveURL(/[?&]code=DUPLICATE_LOAN/);
  await expect(page.getByRole('button', { name: /DUPLICATE_LOAN/ })).toHaveAttribute(
    'aria-pressed',
    'true',
  );
  await expect(rows).toHaveCount(ACB_STABLE_ERRORS.DUPLICATE_LOAN);
  await expect(rows.first()).toContainText('ACB-0000002');

  // ...or with the dropdown.
  await report.getByLabel('Filter by error code').selectOption('INVALID_ZIP');
  await expect(page).toHaveURL(/[?&]code=INVALID_ZIP/);
  await expect(rows).toHaveCount(ACB_STABLE_ERRORS.INVALID_ZIP);
  await expect(rows.first()).toContainText('ACB-0000005');
  await expect(rows.first()).toContainText('7820');

  await report.getByLabel('Filter by error code').selectOption('');
  await expect(rows).toHaveCount(totalErrors);
});

test('uploading the same file again is recorded as a Duplicate of the first batch', async ({
  page,
}) => {
  const upload = await uploadThroughUi(page);

  expect(upload.status).toBe(200);
  expect(upload.batch.status).toBe('Duplicate');
  expect(upload.batch.duplicateOfBatchId).toBe(batch.id);

  const result = page.getByTestId('import-result');
  await expect(result.locator('[data-import-status]')).toHaveAttribute(
    'data-import-status',
    'Duplicate',
  );
  await expect(result.getByTestId('duplicate-notice')).toContainText(
    `already imported as batch #${String(batch.id)}`,
  );
  await expect(
    page.getByTestId('import-history').locator('[data-import-status="Duplicate"]').first(),
  ).toBeVisible();

  await result.getByRole('link', { name: 'View the original import' }).click();
  await expect(page).toHaveURL(new RegExp(`/imports/${String(batch.id)}$`));
});
