import type { ImportError } from '../api/types';

/** Quotes a CSV field per RFC 4180 when it contains a delimiter, quote or line break. */
export function csvField(value: string | number | null | undefined): string {
  if (value === null || value === undefined) return '';
  const text = String(value);
  // Neutralize spreadsheet formula injection for values that start with = + - @ (OWASP guidance).
  const safe = /^[=+\-@\t\r]/.test(text) && Number.isNaN(Number(text)) ? `'${text}` : text;
  return /[",\r\n]/.test(safe) ? `"${safe.replace(/"/g, '""')}"` : safe;
}

export function toCsv<T>(
  rows: readonly T[],
  columns: readonly { header: string; value: (row: T) => string | number | null | undefined }[],
): string {
  const lines = [columns.map((c) => csvField(c.header)).join(',')];
  for (const row of rows) lines.push(columns.map((c) => csvField(c.value(row))).join(','));
  return `${lines.join('\r\n')}\r\n`;
}

/** Triggers a browser download of text content. */
export function downloadText(
  content: string,
  fileName: string,
  mimeType = 'text/csv;charset=utf-8',
) {
  const blob = new Blob([content], { type: mimeType });
  const url = URL.createObjectURL(blob);
  const link = document.createElement('a');
  link.href = url;
  link.download = fileName;
  link.style.display = 'none';
  document.body.appendChild(link);
  link.click();
  link.remove();
  // Revoke on the next tick so the browser has started the download.
  setTimeout(() => {
    URL.revokeObjectURL(url);
  }, 0);
}

/** Column layout of the downloadable import error report. */
export const ERROR_CSV_COLUMNS = [
  { header: 'Row', value: (e: ImportError) => e.rowNumber },
  { header: 'Loan number', value: (e: ImportError) => e.loanNumber },
  { header: 'Field', value: (e: ImportError) => e.field },
  { header: 'Code', value: (e: ImportError) => e.code },
  { header: 'Message', value: (e: ImportError) => e.message },
  { header: 'Raw value', value: (e: ImportError) => e.rawValue },
];
