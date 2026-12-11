import { expect, test } from '@playwright/test';

test('filtering loans by Lapsed and opening one shows its lapsed coverage finding', async ({
  page,
}) => {
  await page.goto('/loans');
  await expect(page.getByTestId('loan-row').first()).toBeVisible();

  const filtered = page.waitForResponse(
    (r) => r.url().includes('/api/loans?') && r.url().includes('status=Lapsed') && r.ok(),
  );
  await page.getByRole('button', { name: 'Lapsed', exact: true }).click();
  await filtered;

  await expect(page).toHaveURL(/[?&]status=Lapsed/);
  const rows = page.getByTestId('loan-row');
  await expect(rows.first()).toBeVisible();
  // Every row shown is Lapsed (the table keeps old rows dimmed while refetching, so poll).
  await expect(rows.locator('[data-status]:not([data-status="Lapsed"])')).toHaveCount(0);

  const first = rows.first();
  const loanNumber = (await first.getByRole('link').textContent())?.trim() ?? '';
  expect(loanNumber).not.toBe('');
  await first.getByRole('link', { name: loanNumber }).click();

  await expect(page).toHaveURL(/\/loans\/\d+$/);
  const header = page.getByTestId('loan-header');
  await expect(header.getByRole('heading', { name: loanNumber })).toBeVisible();
  await expect(header.locator('[data-status]')).toHaveAttribute('data-status', 'Lapsed');
  await expect(page.getByRole('note')).toContainText('Why this loan needs attention');

  const findings = page.getByTestId('finding');
  await expect(findings.first()).toBeVisible();
  await expect(findings.filter({ has: page.locator('[data-status="Lapsed"]') })).not.toHaveCount(0);
  await expect(page.getByTestId('policies')).toBeVisible();
});
