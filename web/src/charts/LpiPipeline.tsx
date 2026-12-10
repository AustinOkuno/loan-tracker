import { ChevronRight, Mail, MailWarning, ShieldAlert, type LucideIcon } from 'lucide-react';
import { Link } from 'react-router';
import type { DashboardSummary, LpiStage } from '../api/types';
import { Card } from '../components/Card';
import { formatNumber } from '../lib/format';
import { LPI_META } from '../lib/status';

const STEPS: {
  stage: Exclude<LpiStage, 'None'>;
  key: keyof DashboardSummary['byLpiStage'];
  icon: LucideIcon;
  window: string;
}[] = [
  { stage: 'FirstNotice', key: 'firstNotice', icon: Mail, window: 'Lapsed 0–29 days' },
  { stage: 'SecondNotice', key: 'secondNotice', icon: MailWarning, window: 'Lapsed 30–44 days' },
  {
    stage: 'ForcePlace',
    key: 'forcePlace',
    icon: ShieldAlert,
    window: 'Lapsed 45+ days or never insured',
  },
];

/** Lender-placed insurance workflow: how many loans sit at each escalation step. */
export function LpiPipeline({ byLpiStage }: { byLpiStage: DashboardSummary['byLpiStage'] }) {
  return (
    <Card
      title="Lender-placed insurance pipeline"
      description="Loans with lapsed or missing coverage move from notices to force-placement."
      data-testid="lpi-pipeline"
    >
      <ol className="grid gap-3 sm:grid-cols-[1fr_auto_1fr_auto_1fr] sm:items-stretch">
        {STEPS.map(({ stage, key, icon: Icon, window }, i) => (
          <li key={stage} className="contents">
            {i > 0 && (
              <ChevronRight
                className="hidden size-5 self-center text-slate-300 sm:block"
                aria-hidden
              />
            )}
            <Link
              to={`/loans?lpiStage=${stage}`}
              className={`flex flex-col rounded-lg border p-4 transition-colors hover:bg-slate-50 ${
                stage === 'ForcePlace' ? 'border-rose-200 bg-rose-50/40' : 'border-line'
              }`}
              data-testid={`lpi-${stage}`}
            >
              <span className="text-ink-muted text-xs font-medium tracking-wide uppercase">
                Step {i + 1}
              </span>
              <span className="text-ink mt-1 flex items-center gap-2 text-sm font-medium whitespace-nowrap">
                <Icon
                  className={`size-4 shrink-0 ${stage === 'ForcePlace' ? 'text-status-lapsed' : 'text-navy-700'}`}
                  aria-hidden
                />
                {LPI_META[stage].label}
              </span>
              <span className="mt-2 text-3xl font-semibold tracking-tight">
                {formatNumber(byLpiStage[key])}
              </span>
              <span className="text-ink-muted mt-1 text-xs">{window}</span>
            </Link>
          </li>
        ))}
      </ol>
      <p className="text-ink-muted mt-4 text-sm">
        <span className="text-ink tabular font-semibold">
          {formatNumber(byLpiStage.firstNotice + byLpiStage.secondNotice + byLpiStage.forcePlace)}
        </span>{' '}
        loans are in the LPI workflow. Notices go to the borrower first; force-placed coverage is
        billed to the loan.
      </p>
    </Card>
  );
}
