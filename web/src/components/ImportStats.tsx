import type { ImportBatch } from '../api/types';
import { formatDuration, formatNumber, formatPercent } from '../lib/format';

function Stat({
  label,
  value,
  unit,
  testId,
}: {
  label: string;
  value: string;
  unit?: string;
  testId?: string;
}) {
  return (
    <div className="rounded-lg bg-slate-50 px-3 py-2.5">
      <dt className="text-ink-muted text-xs font-medium">{label}</dt>
      <dd className="tabular text-ink mt-0.5 text-lg font-semibold" data-testid={testId}>
        {value}
        {unit && <span className="text-ink-muted ml-1 text-xs font-medium">{unit}</span>}
      </dd>
    </div>
  );
}

/** Headline numbers of an import batch: volume, quality and throughput. */
export function ImportStats({ batch }: { batch: ImportBatch }) {
  return (
    <dl className="grid grid-cols-2 gap-3 sm:grid-cols-4">
      <Stat label="Total rows" value={formatNumber(batch.totalRows)} testId="stat-total-rows" />
      <Stat label="Accepted" value={formatNumber(batch.acceptedRows)} testId="stat-accepted" />
      <Stat label="Rejected" value={formatNumber(batch.rejectedRows)} testId="stat-rejected" />
      <Stat label="Error rate" value={formatPercent(batch.errorRate, 2)} testId="stat-error-rate" />
      <Stat
        label="Throughput"
        value={formatNumber(batch.rowsPerSecond)}
        unit="rows/s"
        testId="stat-rows-per-second"
      />
      <Stat label="Duration" value={formatDuration(batch.durationMs)} />
      <Stat label="Loans inserted" value={formatNumber(batch.insertedLoans)} />
      <Stat label="Loans updated" value={formatNumber(batch.updatedLoans)} />
      <Stat label="Loans unchanged" value={formatNumber(batch.unchangedLoans)} />
    </dl>
  );
}

/**
 * Rejections per validation code as a ranked list with thin single-series bars (one hue; the
 * bar length carries the count). Optional selection turns entries into filter buttons.
 */
export function ErrorsByCode({
  errorsByCode,
  selected,
  onSelect,
}: {
  errorsByCode: Record<string, number>;
  selected?: string | undefined;
  onSelect?: (code: string | undefined) => void;
}) {
  const entries = Object.entries(errorsByCode).sort(
    (a, b) => b[1] - a[1] || a[0].localeCompare(b[0]),
  );
  if (entries.length === 0) return <p className="text-ink-muted text-sm">No validation errors.</p>;
  const max = Math.max(...entries.map(([, n]) => n));

  return (
    <ul className="space-y-1" data-testid="errors-by-code">
      {entries.map(([code, count]) => {
        const isSelected = selected === code;
        const content = (
          <>
            <span className="w-48 shrink-0 truncate text-left font-mono text-xs">{code}</span>
            <span className="relative h-2 flex-1 rounded-full bg-slate-100" aria-hidden>
              <span
                className="bg-navy-700 absolute inset-y-0 left-0 rounded-full"
                style={{ width: `${Math.max((count / max) * 100, 2)}%` }}
              />
            </span>
            <span className="tabular w-14 shrink-0 text-right text-sm font-semibold">
              {formatNumber(count)}
            </span>
          </>
        );
        return (
          <li key={code}>
            {onSelect ? (
              <button
                type="button"
                aria-pressed={isSelected}
                onClick={() => {
                  onSelect(isSelected ? undefined : code);
                }}
                className={`flex w-full items-center gap-3 rounded-md px-2 py-1.5 hover:bg-slate-50 ${isSelected ? 'bg-sky-50 ring-1 ring-sky-200' : ''}`}
              >
                {content}
              </button>
            ) : (
              <div className="flex items-center gap-3 px-2 py-1.5">{content}</div>
            )}
          </li>
        );
      })}
    </ul>
  );
}
