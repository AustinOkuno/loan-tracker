import { screen, waitFor, within } from '@testing-library/react';
import { importBatches, importErrors } from '../mocks/fixtures';
import { renderRoute, searchOf } from '../test/render';

const batch = importBatches.find((b) => b.id === 11)!;
const errors = importErrors.get(11)!;

describe('ImportDetailPage', () => {
  it('shows the batch summary and a paged error report', async () => {
    renderRoute('/imports/11');
    expect(await screen.findByRole('heading', { level: 1, name: batch.fileName })).toBeVisible();
    const rows = await screen.findAllByTestId('error-row');
    expect(rows).toHaveLength(Math.min(25, errors.length));
    expect(rows[0]).toHaveTextContent(String(errors[0]!.rowNumber));
  });

  it('filters the report by error code via the URL', async () => {
    const { user, router } = renderRoute('/imports/11');
    await screen.findAllByTestId('error-row');
    await user.selectOptions(screen.getByLabelText('Filter by error code'), 'INVALID_ZIP');
    await waitFor(() => {
      expect(searchOf(router).get('code')).toBe('INVALID_ZIP');
    });
    await waitFor(() => {
      for (const row of screen.getAllByTestId('error-row'))
        expect(row).toHaveTextContent('INVALID_ZIP');
    });
  });

  it('downloads every error row (all pages) as CSV', async () => {
    let blob: Blob | undefined;
    const createObjectURL = vi.fn((b: Blob) => {
      blob = b;
      return 'blob:report';
    });
    Object.assign(URL, { createObjectURL, revokeObjectURL: vi.fn() });
    const click = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(vi.fn());

    const { user } = renderRoute('/imports/11');
    await screen.findAllByTestId('error-row');
    await user.click(screen.getByRole('button', { name: /download csv/i }));

    await waitFor(() => {
      expect(click).toHaveBeenCalled();
    });
    const anchor = click.mock.contexts[0] as HTMLAnchorElement;
    expect(anchor.download).toBe('ACB_portfolio_20261207_errors.csv');
    const lines = (await blob!.text()).trimEnd().split('\r\n');
    expect(lines[0]).toBe('Row,Loan number,Field,Code,Message,Raw value');
    expect(lines).toHaveLength(errors.length + 1);
  });

  it('shows not found for an unknown batch', async () => {
    renderRoute('/imports/4040');
    expect(await screen.findByText('Import not found')).toBeInTheDocument();
  });

  it('renders the error report section with the code filter', async () => {
    renderRoute('/imports/11');
    const report = await screen.findByTestId('error-report');
    expect(within(report).getByRole('option', { name: 'All codes' })).toBeInTheDocument();
  });
});
