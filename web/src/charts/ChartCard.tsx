import { BarChart3, Table2 } from 'lucide-react';
import { useState, type ReactNode } from 'react';
import { Card } from '../components/Card';

interface ChartCardProps {
  title: string;
  description?: ReactNode;
  chart: ReactNode;
  table: ReactNode;
  legend?: ReactNode;
  footer?: ReactNode;
  testId?: string;
}

/** A chart with an accessible table view one click away (values are never hover-only). */
export function ChartCard({
  title,
  description,
  chart,
  table,
  legend,
  footer,
  testId,
}: ChartCardProps) {
  const [showTable, setShowTable] = useState(false);
  return (
    <Card
      title={title}
      description={description}
      data-testid={testId}
      actions={
        <button
          type="button"
          aria-pressed={showTable}
          onClick={() => {
            setShowTable((v) => !v);
          }}
          className="border-line text-ink-muted hover:text-ink inline-flex items-center gap-1.5 rounded-md border px-2 py-1 text-xs font-medium hover:bg-slate-50"
        >
          {showTable ? (
            <BarChart3 className="size-3.5" aria-hidden />
          ) : (
            <Table2 className="size-3.5" aria-hidden />
          )}
          {showTable ? 'Chart' : 'Table'}
          <span className="sr-only"> view of {title}</span>
        </button>
      }
    >
      {showTable ? (
        table
      ) : (
        <>
          {legend}
          {chart}
        </>
      )}
      {footer}
    </Card>
  );
}

export function DataTable({
  caption,
  headers,
  rows,
}: {
  caption: string;
  headers: string[];
  rows: (string | number)[][];
}) {
  return (
    <div className="overflow-x-auto">
      <table className="w-full text-sm">
        <caption className="sr-only">{caption}</caption>
        <thead>
          <tr className="border-line text-ink-muted border-b text-left text-xs font-medium">
            {headers.map((h, i) => (
              <th
                key={h}
                scope="col"
                className={`py-2 pr-4 font-medium ${i > 0 ? 'text-right' : ''}`}
              >
                {h}
              </th>
            ))}
          </tr>
        </thead>
        <tbody>
          {rows.map((row) => (
            <tr key={String(row[0])} className="border-line border-b last:border-0">
              {row.map((cell, i) =>
                i === 0 ? (
                  <th key={i} scope="row" className="py-2 pr-4 text-left font-medium">
                    {cell}
                  </th>
                ) : (
                  <td key={i} className="tabular py-2 pr-4 text-right">
                    {cell}
                  </td>
                ),
              )}
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

/** Tooltip shell: the value leads, the label follows; series keyed with a short line. */
export function TooltipBox({
  title,
  rows,
}: {
  title: string;
  rows: { key: string; color: string; label: string; value: string }[];
}) {
  return (
    <div className="border-line min-w-44 rounded-lg border bg-white px-3 py-2 text-xs shadow-lg">
      <p className="text-ink mb-1.5 font-medium">{title}</p>
      <ul className="space-y-1">
        {rows.map((r) => (
          <li key={r.key} className="flex items-center gap-2">
            <span
              className="h-0.5 w-3 rounded-full"
              style={{ backgroundColor: r.color }}
              aria-hidden
            />
            <span className="tabular text-ink font-semibold">{r.value}</span>
            <span className="text-ink-muted">{r.label}</span>
          </li>
        ))}
      </ul>
    </div>
  );
}

export const AXIS_TICK = { fill: '#5c6470', fontSize: 12 };
export const GRID_STROKE = '#e7e7e7';
export const BASELINE_STROKE = '#c2c2c2';
