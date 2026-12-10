import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { http, HttpResponse } from 'msw';
import { server } from '../mocks/server';
import { renderRoute } from '../test/render';

const csv = [
  'LoanNumber,BorrowerName',
  ...Array.from({ length: 100 }, (_, i) => `ACB-${String(i + 1).padStart(7, '0')},Borrower ${i}`),
].join('\n');

async function chooseLender(user: ReturnType<typeof userEvent.setup>, code: string) {
  const select = screen.getByLabelText('Lender');
  await waitFor(() => {
    expect(select).toBeEnabled();
  });
  await user.selectOptions(select, code);
}

describe('ImportsPage', () => {
  it('lists import history', async () => {
    renderRoute('/imports');
    const history = await screen.findByTestId('import-history');
    expect(await within(history).findByText('ACB_portfolio_20261207.csv')).toBeInTheDocument();
  });

  it('loads lenders and restricts the file picker to the lender format', async () => {
    const { user } = renderRoute('/imports');
    await chooseLender(user, 'HCFCU');
    expect(screen.getByLabelText('Portfolio file')).toHaveAttribute('accept', '.json');
    expect(screen.getByText(/sends JSON \(\.json\) files/)).toBeInTheDocument();
  });

  it('uploads a file and shows throughput, error rate and errors by code', async () => {
    const { user } = renderRoute('/imports');
    await chooseLender(user, 'ACB');
    await user.upload(
      screen.getByLabelText('Portfolio file'),
      new File([csv], 'ACB_portfolio_20261208.csv', { type: 'text/csv' }),
    );
    await user.click(screen.getByRole('button', { name: /upload and import/i }));

    const result = await screen.findByTestId('import-result', {}, { timeout: 3000 });
    expect(result).toHaveTextContent('ACB_portfolio_20261208.csv');
    expect(within(result).getByTestId('stat-total-rows')).toHaveTextContent('100');
    expect(within(result).getByTestId('stat-rejected')).toHaveTextContent('2');
    expect(within(result).getByTestId('stat-error-rate')).toHaveTextContent('2.00%');
    expect(within(result).getByTestId('stat-rows-per-second')).toHaveTextContent(/rows\/s$/);
    expect(within(result).getByTestId('errors-by-code')).toHaveTextContent('INVALID_ZIP');
    expect(within(result).getByRole('link', { name: /error report/i })).toHaveAttribute(
      'href',
      expect.stringMatching(/^\/imports\/\d+$/),
    );
  });

  it('shows the problem details of a 400 response', async () => {
    server.use(
      http.post('*/api/imports', () =>
        HttpResponse.json(
          {
            type: 'https://tools.ietf.org/html/rfc9110#section-15.5.1',
            title: 'File format mismatch',
            status: 400,
            detail: "ACB sends Csv files; expected a .csv file but got 'renamed.csv'.",
          },
          { status: 400, headers: { 'Content-Type': 'application/problem+json' } },
        ),
      ),
    );
    const { user } = renderRoute('/imports');
    await chooseLender(user, 'ACB');
    await user.upload(screen.getByLabelText('Portfolio file'), new File([csv], 'renamed.csv'));
    await user.click(screen.getByRole('button', { name: /upload and import/i }));

    const error = await screen.findByTestId('upload-error');
    expect(error).toHaveTextContent('File format mismatch');
    expect(error).toHaveTextContent("expected a .csv file but got 'renamed.csv'");
    expect(screen.queryByTestId('import-result')).not.toBeInTheDocument();
  });

  it('validates the extension before uploading', async () => {
    renderRoute('/imports');
    const user = userEvent.setup({ applyAccept: false });
    await chooseLender(user, 'GCS');
    await user.upload(screen.getByLabelText('Portfolio file'), new File(['{}'], 'loans.json'));
    await user.click(screen.getByRole('button', { name: /upload and import/i }));
    expect(await screen.findByRole('alert')).toHaveTextContent(
      'GCS sends XML files. Choose a .xml file.',
    );
  });

  it('explains a duplicate file', async () => {
    const { user } = renderRoute('/imports');
    await chooseLender(user, 'ACB');
    await user.upload(
      screen.getByLabelText('Portfolio file'),
      new File([csv], 'ACB_duplicate.csv', { type: 'text/csv' }),
    );
    await user.click(screen.getByRole('button', { name: /upload and import/i }));
    const result = await screen.findByTestId('import-result', {}, { timeout: 3000 });
    // The API records the re-send as its own batch; the notice must name the original one.
    expect(within(result).getByTestId('duplicate-notice')).toHaveTextContent(
      /already imported as batch #\d+/,
    );
    expect(within(result).queryByTestId('stat-total-rows')).not.toBeInTheDocument();
    const original = within(result).getByRole('link', { name: /view the original import/i });
    expect(original.getAttribute('href')).toMatch(/^\/imports\/\d+$/);
    expect(result).toHaveTextContent('Duplicate');
  });
});
