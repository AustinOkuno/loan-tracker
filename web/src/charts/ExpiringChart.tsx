import { Link } from 'react-router';
import {
  Bar,
  BarChart,
  CartesianGrid,
  LabelList,
  Rectangle,
  ResponsiveContainer,
  Tooltip,
  XAxis,
  YAxis,
  type BarShapeProps,
} from 'recharts';
import type { DashboardSummary } from '../api/types';
import { formatNumber } from '../lib/format';
import { STATUS_META } from '../lib/status';
import { ChartCard, DataTable, TooltipBox } from './ChartCard';
import { ANIMATE, AXIS_TICK, BASELINE_STROKE, GRID_STROKE } from './theme';

const HEIGHT = 200;
// Within 30 days is the ExpiringSoon window, so it wears the warning color; 60/90 are look-ahead.
const LOOKAHEAD = '#8a94a3';

export function ExpiringChart({ expiring }: { expiring: DashboardSummary['expiring'] }) {
  const data = [
    {
      bucket: '≤ 30 days',
      days: 30,
      count: expiring.within30,
      color: STATUS_META.ExpiringSoon.color,
    },
    { bucket: '≤ 60 days', days: 60, count: expiring.within60, color: LOOKAHEAD },
    { bucket: '≤ 90 days', days: 90, count: expiring.within90, color: LOOKAHEAD },
  ];
  return (
    <ChartCard
      title="Coverage expiring soon"
      description="Loans whose in-force required coverage ends within N days (cumulative)."
      testId="expiring"
      chart={
        <div style={{ height: HEIGHT }}>
          <ResponsiveContainer
            width="100%"
            height="100%"
            initialDimension={{ width: 360, height: HEIGHT }}
          >
            <BarChart data={data} margin={{ top: 20, right: 8, bottom: 0, left: 4 }}>
              <CartesianGrid vertical={false} stroke={GRID_STROKE} />
              <XAxis
                dataKey="bucket"
                tick={AXIS_TICK}
                tickLine={false}
                axisLine={{ stroke: BASELINE_STROKE }}
              />
              <YAxis
                allowDecimals={false}
                tick={AXIS_TICK}
                tickLine={false}
                axisLine={false}
                tickFormatter={formatNumber}
                width={48}
              />
              <Tooltip
                cursor={{ fill: 'rgba(15, 23, 42, 0.04)' }}
                content={({ active, payload }) => {
                  const row = payload[0]?.payload as (typeof data)[number] | undefined;
                  if (!active || !row) return null;
                  return (
                    <TooltipBox
                      title={`Coverage ending within ${row.days} days`}
                      rows={[
                        {
                          key: 'c',
                          color: row.color,
                          label: 'loans',
                          value: formatNumber(row.count),
                        },
                      ]}
                    />
                  );
                }}
              />
              <Bar
                isAnimationActive={ANIMATE}
                dataKey="count"
                barSize={24}
                radius={[4, 4, 0, 0]}
                shape={(props: BarShapeProps) => {
                  const row = props.payload as (typeof data)[number] | undefined;
                  return <Rectangle {...props} fill={row?.color ?? props.fill} />;
                }}
              >
                <LabelList
                  dataKey="count"
                  position="top"
                  formatter={(v) => formatNumber(Number(v))}
                  style={{ fill: '#191919', fontSize: 12, fontWeight: 600 }}
                />
              </Bar>
            </BarChart>
          </ResponsiveContainer>
        </div>
      }
      table={
        <DataTable
          caption="Coverage expiring soon"
          headers={['Window', 'Loans']}
          rows={data.map((d) => [d.bucket, formatNumber(d.count)])}
        />
      }
      footer={
        <Link
          to="/loans?sort=coverageEndsOn"
          className="text-accent mt-3 inline-block text-sm font-medium hover:underline"
        >
          View loans by soonest expiration →
        </Link>
      }
    />
  );
}
