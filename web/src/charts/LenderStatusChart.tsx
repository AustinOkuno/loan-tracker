import { useNavigate } from 'react-router';
import { Bar, BarChart, CartesianGrid, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts';
import { COVERAGE_STATUSES, type LenderStats } from '../api/types';
import { formatNumber, formatPercent } from '../lib/format';
import { STATUS_META } from '../lib/status';
import { ChartCard, DataTable, TooltipBox } from './ChartCard';
import { AXIS_TICK, BASELINE_STROKE, GRID_STROKE } from './theme';
import { StatusLegend } from './StatusLegend';

type Row = LenderStats & Record<string, unknown>;

export function LenderStatusChart({ byLender }: { byLender: LenderStats[] }) {
  const navigate = useNavigate();
  const height = Math.max(140, byLender.length * 52 + 40);
  const data: Row[] = byLender.map((l) => ({ ...l, ...l.byStatus }));

  return (
    <ChartCard
      title="Coverage status by lender"
      description="Loan counts per lender, stacked by status. Select a lender to see its loans."
      testId="lender-status"
      legend={<StatusLegend />}
      chart={
        <div style={{ height }}>
          <ResponsiveContainer width="100%" height="100%" initialDimension={{ width: 520, height }}>
            <BarChart
              data={data}
              layout="vertical"
              margin={{ top: 0, right: 16, bottom: 0, left: 0 }}
              barCategoryGap={14}
            >
              <CartesianGrid horizontal={false} stroke={GRID_STROKE} />
              <XAxis
                type="number"
                allowDecimals={false}
                tick={AXIS_TICK}
                tickLine={false}
                axisLine={{ stroke: BASELINE_STROKE }}
                tickFormatter={formatNumber}
              />
              <YAxis
                type="category"
                dataKey="lenderCode"
                width={64}
                tick={AXIS_TICK}
                tickLine={false}
                axisLine={{ stroke: BASELINE_STROKE }}
              />
              <Tooltip
                cursor={{ fill: 'rgba(15, 23, 42, 0.04)' }}
                content={({ active, payload }) => {
                  const row = payload[0]?.payload as Row | undefined;
                  if (!active || !row) return null;
                  return (
                    <TooltipBox
                      title={`${row.lenderName} · ${formatNumber(row.needsAttention)} need attention (${formatPercent(row.totalLoans ? row.needsAttention / row.totalLoans : 0)})`}
                      rows={[...COVERAGE_STATUSES].reverse().map((s) => ({
                        key: s,
                        color: STATUS_META[s].color,
                        label: STATUS_META[s].label,
                        value: formatNumber(row.byStatus[STATUS_META[s].key]),
                      }))}
                    />
                  );
                }}
              />
              {COVERAGE_STATUSES.map((s) => (
                <Bar
                  key={s}
                  dataKey={STATUS_META[s].key}
                  name={STATUS_META[s].label}
                  stackId="status"
                  fill={STATUS_META[s].color}
                  stroke="#ffffff"
                  strokeWidth={2}
                  barSize={24}
                  className="cursor-pointer"
                  isAnimationActive={false}
                  onClick={(entry) => {
                    const row = entry.payload as Row | undefined;
                    if (row) void navigate(`/loans?lender=${row.lenderCode}`);
                  }}
                />
              ))}
            </BarChart>
          </ResponsiveContainer>
        </div>
      }
      table={
        <DataTable
          caption="Coverage status by lender"
          headers={[
            'Lender',
            'Loans',
            'Needs attention',
            ...COVERAGE_STATUSES.map((s) => STATUS_META[s].label),
          ]}
          rows={byLender.map((l) => [
            `${l.lenderName} (${l.lenderCode})`,
            formatNumber(l.totalLoans),
            formatNumber(l.needsAttention),
            ...COVERAGE_STATUSES.map((s) => formatNumber(l.byStatus[STATUS_META[s].key])),
          ])}
        />
      }
    />
  );
}
