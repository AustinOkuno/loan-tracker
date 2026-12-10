import { screen, within } from '@testing-library/react';
import { loans } from '../mocks/fixtures';
import { renderRoute } from '../test/render';

describe('LoanDetailPage', () => {
  it('shows loan info, policies with in-force state, and findings', async () => {
    const loan = loans.find((l) => l.status === 'Lapsed' && l.policies.length > 0)!;
    renderRoute(`/loans/${loan.id}`);

    expect(await screen.findByRole('heading', { level: 1, name: loan.loanNumber })).toBeVisible();
    expect(screen.getByTestId('loan-header')).toHaveTextContent(loan.borrowerName);

    const policies = screen.getByTestId('policies');
    for (const p of loan.policies) expect(policies).toHaveTextContent(p.policyNumber);
    const bodyRows = within(policies).getAllByRole('row').slice(1);
    expect(bodyRows).toHaveLength(loan.policies.length);
    for (const p of loan.policies) {
      const row = bodyRows.find((r) => r.textContent.includes(p.policyNumber))!;
      expect(row).toHaveTextContent(p.inForce ? 'In force' : 'Not in force');
    }

    const findings = screen.getByRole('heading', { name: 'Coverage findings' }).closest('section')!;
    for (const f of loan.findings) expect(findings).toHaveTextContent(f.reason);
  });

  it('shows not found for an unknown loan', async () => {
    renderRoute('/loans/999999');
    expect(await screen.findByText('Loan not found')).toBeInTheDocument();
  });
});
