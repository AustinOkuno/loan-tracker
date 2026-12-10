import {
  Ban,
  CheckCircle2,
  CircleAlert,
  CircleDashed,
  Clock,
  Copy,
  FileWarning,
  Loader2,
  Scale,
  ShieldAlert,
  ShieldCheck,
  ShieldQuestion,
  type LucideIcon,
} from 'lucide-react';
import type { CoverageStatus, ImportStatus, LpiStage } from '../api/types';
import { IMPORT_STATUS_META, LPI_META, STATUS_META } from '../lib/status';

const STATUS_ICONS: Record<CoverageStatus, LucideIcon> = {
  Compliant: ShieldCheck,
  ExpiringSoon: Clock,
  Underinsured: Scale,
  Lapsed: ShieldAlert,
  Missing: ShieldQuestion,
};

export function StatusIcon({
  status,
  className = 'size-3.5',
}: {
  status: CoverageStatus;
  className?: string;
}) {
  const Icon = STATUS_ICONS[status];
  return <Icon className={className} style={{ color: STATUS_META[status].color }} aria-hidden />;
}

/** Coverage status: icon + label on a tint of the status color, so it never relies on color alone. */
export function StatusBadge({ status }: { status: CoverageStatus }) {
  const meta = STATUS_META[status];
  return (
    <span
      className="text-ink inline-flex items-center gap-1.5 rounded-full px-2 py-0.5 text-xs font-medium whitespace-nowrap ring-1 ring-inset"
      style={{
        backgroundColor: `${meta.color}1a`,
        ['--tw-ring-color' as string]: `${meta.color}59`,
      }}
      title={meta.description}
      data-status={status}
    >
      <StatusIcon status={status} />
      {meta.label}
    </span>
  );
}

const LPI_STEP: Record<LpiStage, number> = {
  None: 0,
  FirstNotice: 1,
  SecondNotice: 2,
  ForcePlace: 3,
};

/** LPI stage with a three-pip progress indicator (first notice → second notice → force place). */
export function LpiBadge({ stage }: { stage: LpiStage }) {
  if (stage === 'None') return <span className="text-ink-muted text-xs">—</span>;
  const step = LPI_STEP[stage];
  return (
    <span
      className="text-ink inline-flex items-center gap-1.5 text-xs font-medium whitespace-nowrap"
      title={LPI_META[stage].description}
    >
      <span className="flex gap-0.5" aria-hidden>
        {[1, 2, 3].map((i) => (
          <span
            key={i}
            className={`h-2.5 w-1.5 rounded-sm ${i <= step ? 'bg-navy-800' : 'bg-slate-200'}`}
          />
        ))}
      </span>
      {LPI_META[stage].label}
    </span>
  );
}

const IMPORT_ICONS: Record<ImportStatus, LucideIcon> = {
  Pending: CircleDashed,
  Processing: Loader2,
  Completed: CheckCircle2,
  CompletedWithErrors: FileWarning,
  Failed: Ban,
  Duplicate: Copy,
};

const TONE_CLASSES = {
  neutral: 'bg-slate-100 text-slate-700 ring-slate-200',
  info: 'bg-sky-50 text-sky-800 ring-sky-200',
  good: 'bg-emerald-50 text-emerald-800 ring-emerald-200',
  warning: 'bg-amber-50 text-amber-900 ring-amber-200',
  critical: 'bg-rose-50 text-rose-800 ring-rose-200',
} as const;

export function ImportStatusBadge({ status }: { status: ImportStatus }) {
  const meta = IMPORT_STATUS_META[status];
  const Icon = IMPORT_ICONS[status];
  return (
    <span
      className={`inline-flex items-center gap-1 rounded-full px-2 py-0.5 text-xs font-medium whitespace-nowrap ring-1 ring-inset ${TONE_CLASSES[meta.tone]}`}
      data-import-status={status}
    >
      <Icon className="size-3.5" aria-hidden />
      {meta.label}
    </span>
  );
}

export function ErrorCodeBadge({ code }: { code: string }) {
  return (
    <span className="inline-flex items-center gap-1 rounded bg-slate-100 px-1.5 py-0.5 font-mono text-[11px] font-medium text-slate-700">
      <CircleAlert className="size-3 text-slate-500" aria-hidden />
      {code}
    </span>
  );
}
