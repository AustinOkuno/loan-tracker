import { screen, waitFor } from '@testing-library/react';
import { http } from 'msw';
import { server } from '../mocks/server';
import { renderRoute, searchOf } from '../test/render';

/** Records the query string of every /api/loans request. */
function captureLoanRequests() {
  const seen: URLSearchParams[] = [];
  server.events.on('request:start', ({ request }) => {
    const url = new URL(request.url);
    if (url.pathname === '/api/loans') seen.push(url.searchParams);
  });
  return seen;
}

afterEach(() => {
  server.events.removeAllListeners();
});

describe('LoansPage', () => {
  it('renders a page of loans with badges and a pager', async () => {
    renderRoute('/loans');
    const rows = await screen.findAllByTestId('loan-row');
    expect(rows).toHaveLength(25);
    expect(screen.getByRole('navigation', { name: 'Pagination' })).toHaveTextContent(
      /Showing 1–25 of [\d,]+ loans/,
    );
    // Default sort puts the longest-lapsed loans first.
    expect(rows[0]).toHaveTextContent(/\d+ days lapsed/);
  });

  it('applies URL params to the API request', async () => {
    const seen = captureLoanRequests();
    renderRoute('/loans?status=Lapsed&lender=GCS&sort=-principalBalance');
    const rows = await screen.findAllByTestId('loan-row');
    for (const row of rows) {
      expect(row).toHaveTextContent('GCS');
      expect(row).toHaveTextContent('Lapsed');
    }
    const last = seen.at(-1)!;
    expect(last.getAll('status')).toEqual(['Lapsed']);
    expect(last.get('lender')).toBe('GCS');
    expect(last.get('sort')).toBe('-principalBalance');
  });

  it('toggles status filters into the URL and the query', async () => {
    const seen = captureLoanRequests();
    const { user, router } = renderRoute('/loans');
    await screen.findAllByTestId('loan-row');

    await user.click(screen.getByRole('button', { name: 'Missing' }));
    await user.click(screen.getByRole('button', { name: 'Expiring soon' }));

    await waitFor(() => {
      expect(searchOf(router).getAll('status')).toEqual(['Missing', 'ExpiringSoon']);
    });
    expect(screen.getByRole('button', { name: 'Missing' })).toHaveAttribute('aria-pressed', 'true');
    await waitFor(() => {
      expect(seen.at(-1)?.getAll('status')).toEqual(['Missing', 'ExpiringSoon']);
    });
  });

  it('filters by LPI stage and resets to page 1', async () => {
    const { user, router } = renderRoute('/loans?page=2');
    await screen.findAllByTestId('loan-row');
    await user.selectOptions(screen.getByLabelText('LPI stage'), 'ForcePlace');
    await waitFor(() => {
      expect(searchOf(router).get('lpiStage')).toBe('ForcePlace');
    });
    expect(searchOf(router).has('page')).toBe(false);
    await waitFor(() => {
      for (const row of screen.getAllByTestId('loan-row'))
        expect(row).toHaveTextContent('Force place');
    });
  });

  it('debounces the search box into a single request', async () => {
    const seen = captureLoanRequests();
    const { user, router } = renderRoute('/loans');
    await screen.findAllByTestId('loan-row');
    const before = seen.length;

    await user.type(screen.getByRole('searchbox', { name: 'Search' }), 'ACB-00000');

    await waitFor(() => {
      expect(searchOf(router).get('search')).toBe('ACB-00000');
    });
    await waitFor(() => {
      expect(seen.at(-1)?.get('search')).toBe('ACB-00000');
    });
    // One request for the final term, not one per keystroke.
    expect(seen.slice(before).filter((p) => p.has('search'))).toHaveLength(1);
  });

  it('sorts by a column header and flips direction on the second click', async () => {
    const { user, router } = renderRoute('/loans');
    await screen.findAllByTestId('loan-row');
    const header = screen.getByRole('button', { name: /^Loan/ });
    await user.click(header);
    await waitFor(() => {
      expect(searchOf(router).get('sort')).toBe('loanNumber');
    });
    await user.click(screen.getByRole('button', { name: /^Loan/ }));
    await waitFor(() => {
      expect(searchOf(router).get('sort')).toBe('-loanNumber');
    });
    expect(screen.getByRole('columnheader', { name: /^Loan/ })).toHaveAttribute(
      'aria-sort',
      'descending',
    );
  });

  it('shows an empty state when nothing matches', async () => {
    renderRoute('/loans?search=zzzz-no-such-borrower');
    expect(await screen.findByText('No loans match these filters')).toBeInTheDocument();
  });

  it('shows an error state when the request fails', async () => {
    server.use(http.get('*/api/loans', () => Response.error()));
    renderRoute('/loans');
    expect(await screen.findByRole('alert')).toHaveTextContent(/could not reach the api/i);
  });
});
