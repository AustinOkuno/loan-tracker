import { screen, within } from '@testing-library/react';
import { http, HttpResponse } from 'msw';
import { buildSummary } from '../mocks/fixtures';
import { server } from '../mocks/server';
import { formatNumber } from '../lib/format';
import { needsAttention } from '../lib/status';
import { renderRoute } from '../test/render';

describe('DashboardPage', () => {
  it('shows KPI tiles computed from the summary', async () => {
    const summary = buildSummary();
    renderRoute('/');

    const total = await screen.findByTestId('kpi-total-loans');
    expect(within(total).getByTestId('kpi-total-loans-value')).toHaveTextContent(
      formatNumber(summary.totalLoans),
    );
    expect(screen.getByTestId('kpi-needs-attention-value')).toHaveTextContent(
      formatNumber(needsAttention(summary.byStatus)),
    );
    expect(screen.getByTestId('kpi-force-place-value')).toHaveTextContent(
      formatNumber(summary.byLpiStage.forcePlace),
    );
    expect(screen.getByTestId('kpi-principal-at-risk-value')).toHaveTextContent(/^\$/);
    expect(screen.getByTestId('kpi-force-place')).toHaveAttribute(
      'href',
      '/loans?lpiStage=ForcePlace',
    );
  });

  it('renders the charts and recent imports', async () => {
    renderRoute('/');
    expect(
      await screen.findByRole('heading', { name: 'Loans by coverage status' }),
    ).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Coverage expiring soon' })).toBeInTheDocument();
    const recent = screen.getByTestId('recent-imports');
    expect(within(recent).getAllByRole('row').length).toBeGreaterThan(1);
  });

  it('offers a table view of a chart', async () => {
    const summary = buildSummary();
    const { user } = renderRoute('/');
    const card = await screen.findByTestId('status-breakdown');
    await user.click(within(card).getByRole('button', { name: /table view/i }));
    const lapsedRow = within(card).getByRole('row', { name: /Lapsed/ });
    expect(lapsedRow).toHaveTextContent(formatNumber(summary.byStatus.lapsed));
  });

  it('shows an empty state when there are no loans', async () => {
    server.use(
      http.get('*/api/dashboard/summary', () =>
        HttpResponse.json({ ...buildSummary(), totalLoans: 0, recentImports: [] }),
      ),
    );
    renderRoute('/');
    expect(await screen.findByText('No loans yet')).toBeInTheDocument();
  });

  it('shows an error state with retry when the API fails', async () => {
    server.use(
      http.get('*/api/dashboard/summary', () =>
        HttpResponse.json(
          { title: 'Internal Server Error', status: 500, detail: 'Database unavailable' },
          { status: 500, headers: { 'Content-Type': 'application/problem+json' } },
        ),
      ),
    );
    renderRoute('/');
    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('Could not load the dashboard');
    expect(alert).toHaveTextContent('Database unavailable');
    expect(within(alert).getByRole('button', { name: /try again/i })).toBeInTheDocument();
  });
});
