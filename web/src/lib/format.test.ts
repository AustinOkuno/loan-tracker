import {
  formatCurrency,
  formatCurrencyCompact,
  formatDate,
  formatDaysLapsed,
  formatDaysUntil,
  formatDuration,
  formatLoanType,
  formatPercent,
  formatRowsPerSecond,
  humanize,
  parseDateOnly,
} from './format';

describe('format', () => {
  it('formats whole-dollar and compact currency', () => {
    expect(formatCurrency(198431.22)).toBe('$198,431');
    expect(formatCurrencyCompact(4_230_000)).toBe('$4.2M');
    expect(formatCurrencyCompact(950_000)).toBe('$950K');
  });

  it('formats ratios as percentages without hiding tiny non-zero rates', () => {
    expect(formatPercent(0.125)).toBe('12.5%');
    expect(formatPercent(0)).toBe('0.0%');
    expect(formatPercent(0.0004)).toBe('<0.1%');
    expect(formatPercent(0.0368, 2)).toBe('3.68%');
  });

  it('parses yyyy-MM-dd as a calendar date with no time zone shift', () => {
    expect(parseDateOnly('2026-03-01').toISOString()).toBe('2026-03-01T00:00:00.000Z');
    expect(formatDate('2026-03-01')).toBe('Mar 1, 2026');
    expect(formatDate(null)).toBe('—');
    expect(() => parseDateOnly('03/01/2026')).toThrow(RangeError);
  });

  it('describes days lapsed and days until expiration', () => {
    expect(formatDaysLapsed(0)).toBe('Lapsed today');
    expect(formatDaysLapsed(1)).toBe('1 day lapsed');
    expect(formatDaysLapsed(46)).toBe('46 days lapsed');
    expect(formatDaysLapsed(null)).toBe('—');
    expect(formatDaysUntil(0)).toBe('Ends today');
    expect(formatDaysUntil(1)).toBe('Ends tomorrow');
    expect(formatDaysUntil(12)).toBe('Ends in 12 days');
    expect(formatDaysUntil(-3)).toBe('Ended 3 days ago');
  });

  it('formats import durations and throughput', () => {
    expect(formatDuration(842)).toBe('842 ms');
    expect(formatDuration(3_420)).toBe('3.4 s');
    expect(formatDuration(125_000)).toBe('2m 05s');
    expect(formatRowsPerSecond(48_210.4)).toBe('48,210 rows/s');
  });

  it('humanizes PascalCase enum values', () => {
    expect(humanize('ExpiringSoon')).toBe('Expiring soon');
    expect(humanize('CompletedWithErrors')).toBe('Completed with errors');
    expect(formatLoanType('Usda')).toBe('USDA');
    expect(formatLoanType('Conventional')).toBe('Conventional');
  });
});
