import { expect, test } from '@playwright/test';
import { formatNumber, type DashboardSummary } from './support';

test('dashboard shows KPI tiles that match the API', async ({ page, request }) => {
  const summary = (await (await request.get('/api/dashboard/summary')).json()) as DashboardSummary;
  expect(summary.totalLoans).toBeGreaterThan(0);

  await page.goto('/');

  await expect(page.getByRole('heading', { name: 'Portfolio overview' })).toBeVisible();
  for (const tile of [
    'kpi-total-loans',
    'kpi-needs-attention',
    'kpi-principal-at-risk',
    'kpi-force-place',
  ]) {
    await expect(page.getByTestId(tile)).toBeVisible();
  }
  await expect(page.getByTestId('kpi-total-loans-value')).toHaveText(
    formatNumber(summary.totalLoans),
  );
  await expect(page.getByTestId('kpi-force-place-value')).toHaveText(
    formatNumber(summary.byLpiStage.forcePlace),
  );
  await expect(page.getByTestId('lpi-pipeline')).toBeVisible();
  await expect(page.getByTestId('recent-imports').getByTestId('import-row').first()).toBeVisible();
});

test('the "needs attention" tile opens the loans page filtered to problem statuses', async ({
  page,
}) => {
  await page.goto('/');

  await page.getByTestId('kpi-needs-attention').click();

  await expect(page).toHaveURL(/\/loans\?.*status=Lapsed/);
  await expect(page.getByRole('button', { name: 'Lapsed', exact: true })).toHaveAttribute(
    'aria-pressed',
    'true',
  );
  await expect(page.getByRole('button', { name: 'Compliant', exact: true })).toHaveAttribute(
    'aria-pressed',
    'false',
  );
  await expect(page.getByTestId('loan-row').first()).toBeVisible();
});
