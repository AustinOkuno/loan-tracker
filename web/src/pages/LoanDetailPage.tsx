import { ArrowLeft, CheckCircle2, CircleSlash } from 'lucide-react';
import type { ReactNode } from 'react';
import { Link, useParams } from 'react-router';
import { ApiError } from '../api/client';
import { useLoan } from '../api/queries';
import type { LoanDetail } from '../api/types';
import { LpiBadge, StatusBadge } from '../components/Badges';
import { Card } from '../components/Card';
import { EmptyState, ErrorState, LoadingState } from '../components/States';
import {
  formatCurrency,
  formatDate,
  formatDateTime,
  formatDaysLapsed,
  formatDaysUntil,
  formatPercent,
  formatLoanType,
} from '../lib/format';
import { LPI_META } from '../lib/status';

function Field({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div>
      <dt className="text-ink-muted text-xs font-medium">{label}</dt>
      <dd className="text-ink mt-0.5 text-sm">{children}</dd>
    </div>
  );
}

const requiresFlood = (zone: string | null) => !!zone && /^[AV]/i.test(zone.trim());

function BackLink() {
  return (
    <Link
      to="/loans"
      className="text-ink-muted hover:text-ink mb-4 inline-flex items-center gap-1 text-sm font-medium"
    >
      <ArrowLeft className="size-4" aria-hidden /> Loans
    </Link>
  );
}

export function LoanDetailPage() {
  const id = Number(useParams().id);
  const { data, isPending, isError, error, refetch } = useLoan(id);

  if (!Number.isInteger(id) || id <= 0 || (error instanceof ApiError && error.isNotFound)) {
    return (
      <>
        <BackLink />
        <Card>
          <EmptyState title="Loan not found">That loan does not exist or was removed.</EmptyState>
        </Card>
      </>
    );
  }
  if (isPending) return <LoadingState label="Loading loan…" />;
  if (isError)
    return (
      <>
        <BackLink />
        <Card>
          <ErrorState
            error={error}
            title="Could not load this loan"
            onRetry={() => void refetch()}
          />
        </Card>
      </>
    );

  return <LoanDetailView loan={data} />;
}

function LoanDetailView({ loan }: { loan: LoanDetail }) {
  const th = 'px-5 py-2.5 text-left text-xs font-medium whitespace-nowrap text-ink-muted';
  const td = 'px-5 py-3 whitespace-nowrap';
  const policies = [...loan.policies].sort(
    (a, b) =>
      a.coverageType.localeCompare(b.coverageType) ||
      b.effectiveDate.localeCompare(a.effectiveDate),
  );

  return (
    <>
      <BackLink />
      <div
        className="mb-6 flex flex-wrap items-start justify-between gap-4"
        data-testid="loan-header"
      >
        <div>
          <h1 className="text-2xl font-semibold tracking-tight">{loan.loanNumber}</h1>
          <p className="text-ink-muted mt-1 text-sm">
            {loan.borrowerName} · {loan.lenderName}
          </p>
        </div>
        <div className="flex flex-wrap items-center gap-3">
          <StatusBadge status={loan.status} />
          {loan.lpiStage !== 'None' && <LpiBadge stage={loan.lpiStage} />}
        </div>
      </div>

      {loan.status !== 'Compliant' && loan.reason && (
        <div
          className="border-line mb-6 rounded-lg border border-l-4 bg-white px-4 py-3 text-sm"
          style={{ borderLeftColor: 'var(--color-status-lapsed)' }}
          role="note"
        >
          <span className="font-medium">Why this loan needs attention: </span>
          {loan.reason}
          {loan.lpiStage !== 'None' && (
            <span className="text-ink-muted"> · {LPI_META[loan.lpiStage].description}</span>
          )}
        </div>
      )}

      <div className="grid gap-6 lg:grid-cols-3">
        <Card title="Borrower and property">
          <dl className="grid gap-4">
            <Field label="Borrower">{loan.borrowerName}</Field>
            <Field label="Property address">
              {loan.propertyStreet}
              <br />
              {loan.propertyCity}, {loan.propertyState} {loan.propertyZip}
            </Field>
            <Field label="FEMA flood zone">
              {loan.floodZone ?? 'Unknown'}
              <span className="text-ink-muted ml-2 text-xs">
                {requiresFlood(loan.floodZone)
                  ? 'Flood insurance required'
                  : 'Flood insurance not required'}
              </span>
            </Field>
          </dl>
        </Card>

        <Card title="Loan">
          <dl className="grid grid-cols-2 gap-4">
            <Field label="Lender">{loan.lenderName}</Field>
            <Field label="Loan type">{formatLoanType(loan.loanType)}</Field>
            <Field label="Original balance">
              <span className="tabular">{formatCurrency(loan.originalBalance)}</span>
            </Field>
            <Field label="Principal balance">
              <span className="tabular font-medium">{formatCurrency(loan.principalBalance)}</span>
            </Field>
            <Field label="Originated">{formatDate(loan.originationDate)}</Field>
            <Field label="Matures">{formatDate(loan.maturityDate)}</Field>
          </dl>
        </Card>

        <Card title="Coverage">
          <dl className="grid grid-cols-2 gap-4">
            <Field label="Status">
              <StatusBadge status={loan.status} />
            </Field>
            <Field label="LPI stage">
              <LpiBadge stage={loan.lpiStage} />
            </Field>
            <Field label="Coverage ends">
              {formatDate(loan.coverageEndsOn)}
              {loan.daysUntilExpiration !== null && (
                <div className="text-ink-muted text-xs">
                  {formatDaysUntil(loan.daysUntilExpiration)}
                </div>
              )}
            </Field>
            <Field label="Lapsed since">
              {formatDate(loan.lapsedSince)}
              {loan.daysLapsed !== null && (
                <div className="text-status-lapsed text-xs font-medium">
                  {formatDaysLapsed(loan.daysLapsed)}
                </div>
              )}
            </Field>
          </dl>
        </Card>
      </div>

      <Card
        title="Coverage findings"
        description="One finding per required coverage type; the loan takes the worst."
        className="mt-6"
        bodyClassName=""
        data-testid="findings"
      >
        <ul className="divide-line divide-y">
          {loan.findings.map((f) => (
            <li
              key={f.coverageType}
              className="flex flex-wrap items-start gap-x-6 gap-y-2 px-5 py-4"
              data-testid="finding"
            >
              <div className="w-24 shrink-0 text-sm font-medium">{f.coverageType}</div>
              <div className="w-36 shrink-0">
                <StatusBadge status={f.status} />
              </div>
              <p className="min-w-60 flex-1 text-sm">{f.reason}</p>
              <div className="text-ink-muted tabular text-right text-sm">
                {f.daysLapsed !== null
                  ? formatDaysLapsed(f.daysLapsed)
                  : f.daysUntilExpiration !== null
                    ? formatDaysUntil(f.daysUntilExpiration)
                    : '—'}
                {f.coverageEndDate && (
                  <div className="text-xs">{formatDate(f.coverageEndDate)}</div>
                )}
              </div>
            </li>
          ))}
        </ul>
      </Card>

      <Card title="Insurance policies" className="mt-6" bodyClassName="" data-testid="policies">
        {policies.length === 0 ? (
          <EmptyState title="No policies on file">
            The lender's file did not include any insurance policy for this loan.
          </EmptyState>
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full text-sm">
              <thead className="border-line border-b bg-slate-50/70">
                <tr>
                  <th scope="col" className={th}>
                    Coverage
                  </th>
                  <th scope="col" className={th}>
                    Carrier
                  </th>
                  <th scope="col" className={th}>
                    Policy
                  </th>
                  <th scope="col" className={`${th} text-right`}>
                    Amount
                  </th>
                  <th scope="col" className={th}>
                    Effective
                  </th>
                  <th scope="col" className={th}>
                    Expires
                  </th>
                  <th scope="col" className={th}>
                    Cancelled
                  </th>
                  <th scope="col" className={th}>
                    In force
                  </th>
                </tr>
              </thead>
              <tbody className="divide-line divide-y">
                {policies.map((p) => (
                  <tr key={p.id} data-testid="policy-row">
                    <td className={`${td} font-medium`}>{p.coverageType}</td>
                    <td className={td}>{p.carrier}</td>
                    <td className={`${td} font-mono text-xs`}>{p.policyNumber}</td>
                    <td className={`${td} tabular text-right`}>
                      {formatCurrency(p.coverageAmount)}
                      <div className="text-ink-muted text-xs">
                        {formatPercent(p.coverageAmount / loan.principalBalance, 0)} of principal
                      </div>
                    </td>
                    <td className={`${td} tabular`}>{formatDate(p.effectiveDate)}</td>
                    <td className={`${td} tabular`}>{formatDate(p.expirationDate)}</td>
                    <td className={`${td} tabular`}>{formatDate(p.cancellationDate)}</td>
                    <td className={td}>
                      {p.inForce ? (
                        <span className="inline-flex items-center gap-1 font-medium text-emerald-800">
                          <CheckCircle2 className="size-4" aria-hidden /> In force
                        </span>
                      ) : (
                        <span className="text-ink-muted inline-flex items-center gap-1">
                          <CircleSlash className="size-4" aria-hidden /> Not in force
                        </span>
                      )}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </Card>

      <p className="text-ink-muted mt-4 text-xs">
        Last updated {formatDateTime(loan.updatedAt)}
        {loan.lastImportBatchId !== null && (
          <>
            {' '}
            from{' '}
            <Link
              to={`/imports/${loan.lastImportBatchId}`}
              className="text-accent font-medium hover:underline"
            >
              import #{loan.lastImportBatchId}
            </Link>
          </>
        )}
      </p>
    </>
  );
}
