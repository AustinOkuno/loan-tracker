import type { LucideIcon } from 'lucide-react';
import type { ReactNode } from 'react';
import { Link } from 'react-router';

interface KpiTileProps {
  label: string;
  value: ReactNode;
  detail?: ReactNode;
  icon: LucideIcon;
  to?: string;
  tone?: 'neutral' | 'critical';
  testId: string;
}

export function KpiTile({
  label,
  value,
  detail,
  icon: Icon,
  to,
  tone = 'neutral',
  testId,
}: KpiTileProps) {
  const body = (
    <>
      <div className="flex items-center justify-between gap-2">
        <p className="text-ink-muted text-sm font-medium">{label}</p>
        <span
          className={`grid size-8 place-items-center rounded-lg ${tone === 'critical' ? 'text-status-lapsed bg-rose-50' : 'text-navy-800 bg-slate-100'}`}
          aria-hidden
        >
          <Icon className="size-4" />
        </span>
      </div>
      <p
        className="text-ink mt-2 text-3xl font-semibold tracking-tight"
        data-testid={`${testId}-value`}
      >
        {value}
      </p>
      {detail !== undefined && <p className="text-ink-muted mt-1 text-sm">{detail}</p>}
    </>
  );
  const className =
    'block rounded-xl border border-line bg-white p-5 shadow-[0_1px_2px_rgba(16,24,40,0.04)]';
  return to ? (
    <Link
      to={to}
      className={`${className} transition-colors hover:border-slate-300 hover:bg-slate-50/60`}
      data-testid={testId}
    >
      {body}
    </Link>
  ) : (
    <div className={className} data-testid={testId}>
      {body}
    </div>
  );
}
