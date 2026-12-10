import { Link } from 'react-router';
import type { ImportBatch } from '../api/types';
import { formatDateTime, formatNumber, formatPercent, formatRowsPerSecond } from '../lib/format';
import { ImportStatusBadge } from './Badges';

/** Import batch list used by the dashboard (recent) and the imports page (history). */
export function ImportsTable({
  batches,
  compact = false,
}: {
  batches: ImportBatch[];
  compact?: boolean;
}) {
  const th = 'px-5 py-2.5 text-left text-xs font-medium text-ink-muted whitespace-nowrap';
  const td = 'px-5 py-3 whitespace-nowrap';
  return (
    <div className="overflow-x-auto">
      <table className="w-full text-sm">
        <thead className="border-line border-b bg-slate-50/70">
          <tr>
            <th scope="col" className={th}>
              File
            </th>
            <th scope="col" className={th}>
              Lender
            </th>
            <th scope="col" className={th}>
              Status
            </th>
            <th scope="col" className={`${th} text-right`}>
              Rows
            </th>
            <th scope="col" className={`${th} text-right`}>
              Error rate
            </th>
            {!compact && (
              <th scope="col" className={`${th} text-right`}>
                Throughput
              </th>
            )}
            <th scope="col" className={th}>
              Received
            </th>
          </tr>
        </thead>
        <tbody className="divide-line divide-y">
          {batches.map((b) => (
            <tr key={b.id} className="hover:bg-slate-50/70" data-testid="import-row">
              <td className={td}>
                <Link to={`/imports/${b.id}`} className="text-accent font-medium hover:underline">
                  {b.fileName}
                </Link>
              </td>
              <td className={td} title={b.lenderName}>
                {b.lenderCode}
              </td>
              <td className={td}>
                <ImportStatusBadge status={b.status} />
              </td>
              <td className={`${td} tabular text-right`}>{formatNumber(b.totalRows)}</td>
              <td className={`${td} tabular text-right`}>
                {b.status === 'Failed' ? '—' : formatPercent(b.errorRate, 2)}
              </td>
              {!compact && (
                <td className={`${td} tabular text-right`}>
                  {b.rowsPerSecond > 0 ? formatRowsPerSecond(b.rowsPerSecond) : '—'}
                </td>
              )}
              <td className={`${td} text-ink-muted`}>{formatDateTime(b.receivedAt)}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}
