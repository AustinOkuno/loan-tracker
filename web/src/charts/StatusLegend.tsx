import { COVERAGE_STATUSES } from '../api/types';
import { StatusIcon } from '../components/Badges';
import { STATUS_META } from '../lib/status';

/** Legend for status-colored marks: swatch (mirrors the bar mark) + icon + text label. */
export function StatusLegend() {
  return (
    <ul
      className="text-ink-muted mb-3 flex flex-wrap gap-x-4 gap-y-1.5 text-xs"
      aria-label="Legend"
    >
      {COVERAGE_STATUSES.map((s) => (
        <li key={s} className="flex items-center gap-1.5">
          <span
            className="size-2.5 rounded-[3px]"
            style={{ backgroundColor: STATUS_META[s].color }}
            aria-hidden
          />
          <StatusIcon status={s} className="size-3" />
          {STATUS_META[s].label}
        </li>
      ))}
    </ul>
  );
}
