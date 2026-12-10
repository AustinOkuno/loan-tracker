import { AlertTriangle, Banknote, Files, ShieldAlert } from 'lucide-react';
import { Link } from 'react-router';
import { useDashboardSummary } from '../api/queries';
import { ExpiringChart } from '../charts/ExpiringChart';
import { LenderStatusChart } from '../charts/LenderStatusChart';
import { LpiPipeline } from '../charts/LpiPipeline';
import { StatusBreakdownChart } from '../charts/StatusBreakdownChart';
import { Card } from '../components/Card';
import { ImportsTable } from '../components/ImportsTable';
import { KpiTile } from '../components/KpiTile';
import { PageHeader } from '../components/PageHeader';
import { EmptyState, ErrorState, LoadingState } from '../components/States';
import {
  formatCurrency,
  formatCurrencyCompact,
  formatDate,
  formatNumber,
  formatPercent,
} from '../lib/format';
import { needsAttention } from '../lib/status';

const ATTENTION_QUERY =
  '/loans?status=ExpiringSoon&status=Underinsured&status=Lapsed&status=Missing';

export function DashboardPage() {
  const { data, isPending, isError, error, refetch } = useDashboardSummary();

  return (
    <>
      <PageHeader
        title="Portfolio overview"
        description={
          data
            ? `Coverage evaluated as of ${formatDate(data.asOf)}`
            : 'Insurance compliance across all serviced loans'
        }
      />
      {isPending ? (
        <LoadingState label="Loading dashboard…" />
      ) : isError ? (
        <Card>
          <ErrorState
            error={error}
            title="Could not load the dashboard"
            onRetry={() => void refetch()}
          />
        </Card>
      ) : data.totalLoans === 0 ? (
        <Card>
          <EmptyState title="No loans yet">
            <p>
              Import a lender portfolio file to start tracking coverage.{' '}
              <Link to="/imports" className="text-accent font-medium hover:underline">
                Go to imports
              </Link>
            </p>
          </EmptyState>
        </Card>
      ) : (
        <div className="space-y-6">
          <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
            <KpiTile
              testId="kpi-total-loans"
              label="Total loans"
              icon={Files}
              value={formatNumber(data.totalLoans)}
              detail={`${formatCurrencyCompact(data.totalPrincipal)} principal`}
              to="/loans"
            />
            <KpiTile
              testId="kpi-needs-attention"
              label="Needs attention"
              icon={AlertTriangle}
              value={formatNumber(needsAttention(data.byStatus))}
              detail={`${formatPercent(needsAttention(data.byStatus) / data.totalLoans)} of loans not compliant`}
              to={ATTENTION_QUERY}
            />
            <KpiTile
              testId="kpi-principal-at-risk"
              label="Principal at risk"
              icon={Banknote}
              value={
                <span title={formatCurrency(data.principalAtRisk)}>
                  {formatCurrencyCompact(data.principalAtRisk)}
                </span>
              }
              detail={`${formatPercent(data.totalPrincipal > 0 ? data.principalAtRisk / data.totalPrincipal : 0)} of total principal`}
            />
            <KpiTile
              testId="kpi-force-place"
              label="Force-place review"
              icon={ShieldAlert}
              tone="critical"
              value={formatNumber(data.byLpiStage.forcePlace)}
              detail="Lapsed 45+ days or never insured"
              to="/loans?lpiStage=ForcePlace"
            />
          </div>

          <div className="grid gap-6 xl:grid-cols-2">
            <StatusBreakdownChart byStatus={data.byStatus} totalLoans={data.totalLoans} />
            <LenderStatusChart byLender={data.byLender} />
          </div>

          <div className="grid gap-6 xl:grid-cols-[minmax(0,2fr)_minmax(0,3fr)]">
            <ExpiringChart expiring={data.expiring} />
            <LpiPipeline byLpiStage={data.byLpiStage} />
          </div>

          <Card
            title="Recent imports"
            description="Latest lender files received"
            bodyClassName=""
            data-testid="recent-imports"
            actions={
              <Link to="/imports" className="text-accent text-sm font-medium hover:underline">
                All imports →
              </Link>
            }
          >
            {data.recentImports.length === 0 ? (
              <EmptyState title="No imports yet">
                Upload a lender file on the Imports page.
              </EmptyState>
            ) : (
              <ImportsTable batches={data.recentImports} compact />
            )}
          </Card>
        </div>
      )}
    </>
  );
}
