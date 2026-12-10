// Display formatting. Locale is fixed to en-US so output is stable across machines and tests.
const LOCALE = 'en-US';

const currency0 = new Intl.NumberFormat(LOCALE, {
  style: 'currency',
  currency: 'USD',
  maximumFractionDigits: 0,
});
const currencyCompact = new Intl.NumberFormat(LOCALE, {
  style: 'currency',
  currency: 'USD',
  notation: 'compact',
  minimumFractionDigits: 0,
  maximumFractionDigits: 1,
});
const integer = new Intl.NumberFormat(LOCALE, { maximumFractionDigits: 0 });
const compact = new Intl.NumberFormat(LOCALE, { notation: 'compact', maximumFractionDigits: 1 });

/** `$1,234,568`: whole dollars, as balances are shown in servicing reports. */
export function formatCurrency(value: number): string {
  return currency0.format(value);
}

/** `$4.2M`, `$950K`, `$120`. For tiles and axes where space is tight. */
export function formatCurrencyCompact(value: number): string {
  return currencyCompact.format(value);
}

export function formatNumber(value: number): string {
  return integer.format(value);
}

export function formatCompactNumber(value: number): string {
  return compact.format(value);
}

/** Ratio 0..1 → `12.5%`. Very small non-zero ratios show as `<0.1%` rather than a misleading `0.0%`. */
export function formatPercent(ratio: number, fractionDigits = 1): string {
  if (ratio > 0 && ratio < 0.001 && fractionDigits <= 1) return '<0.1%';
  return `${(ratio * 100).toFixed(fractionDigits)}%`;
}

/** Parses `yyyy-MM-dd` as a calendar date (no time zone shift). */
export function parseDateOnly(value: string): Date {
  const [y, m, d] = value.split('-').map(Number);
  if (!y || !m || !d) throw new RangeError(`Invalid date: ${value}`);
  return new Date(Date.UTC(y, m - 1, d));
}

const dateFormat = new Intl.DateTimeFormat(LOCALE, {
  year: 'numeric',
  month: 'short',
  day: 'numeric',
  timeZone: 'UTC',
});

/** `2026-03-01` → `Mar 1, 2026`. Null/empty → em dash. */
export function formatDate(value: string | null | undefined): string {
  if (!value) return '—';
  return dateFormat.format(parseDateOnly(value));
}

/** ISO timestamp → `Dec 9, 2026, 2:05 PM` in the viewer's (or the given) time zone. */
export function formatDateTime(value: string | null | undefined, timeZone?: string): string {
  if (!value) return '—';
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return '—';
  return new Intl.DateTimeFormat(LOCALE, {
    year: 'numeric',
    month: 'short',
    day: 'numeric',
    hour: 'numeric',
    minute: '2-digit',
    timeZone,
  }).format(date);
}

function plural(n: number, unit: string): string {
  return `${formatNumber(n)} ${unit}${Math.abs(n) === 1 ? '' : 's'}`;
}

/** Days a loan's required coverage has been lapsed. */
export function formatDaysLapsed(days: number | null | undefined): string {
  if (days === null || days === undefined) return '—';
  if (days === 0) return 'Lapsed today';
  return `${plural(days, 'day')} lapsed`;
}

/** Days until in-force coverage ends. */
export function formatDaysUntil(days: number | null | undefined): string {
  if (days === null || days === undefined) return '—';
  if (days < 0) return `Ended ${plural(-days, 'day')} ago`;
  if (days === 0) return 'Ends today';
  if (days === 1) return 'Ends tomorrow';
  return `Ends in ${plural(days, 'day')}`;
}

/** `842 ms`, `3.4 s`, `2m 05s`. */
export function formatDuration(ms: number): string {
  if (ms < 1000) return `${Math.round(ms)} ms`;
  const seconds = ms / 1000;
  if (seconds < 60) return `${seconds.toFixed(1)} s`;
  const minutes = Math.floor(seconds / 60);
  const rest = Math.round(seconds % 60);
  return `${minutes}m ${String(rest).padStart(2, '0')}s`;
}

/** `48,210 rows/s`. */
export function formatRowsPerSecond(rate: number): string {
  return `${formatNumber(rate)} rows/s`;
}

/** `ExpiringSoon` → `Expiring soon`, `CompletedWithErrors` → `Completed with errors`. */
export function humanize(value: string): string {
  const spaced = value.replace(/([a-z])([A-Z])/g, '$1 $2').toLowerCase();
  return spaced.charAt(0).toUpperCase() + spaced.slice(1);
}

const LOAN_TYPE_LABELS: Record<string, string> = {
  Conventional: 'Conventional',
  Fha: 'FHA',
  Va: 'VA',
  Usda: 'USDA',
  Heloc: 'HELOC',
  Jumbo: 'Jumbo',
};

/** API loan type enum (`Fha`, `Usda`, …) → display label with proper acronyms. */
export function formatLoanType(value: string): string {
  return LOAN_TYPE_LABELS[value] ?? humanize(value);
}
