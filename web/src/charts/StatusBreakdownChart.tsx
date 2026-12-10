import { useNavigate } from 'react-router';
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
import { COVERAGE_STATUSES, type CoverageStatus, type StatusCounts } from '../api/types';
import { formatNumber, formatPercent } from '../lib/format';
import { STATUS_META } from '../lib/status';
import { ChartCard, DataTable, TooltipBox } from './ChartCard';
import { ANIMATE, AXIS_TICK, BASELINE_STROKE, GRID_STROKE } from './theme';

interface Row {
  status: CoverageStatus;
  label: string;
  count: number;
  share: number;
}

const HEIGHT = 230;

export function StatusBreakdownChart({
  byStatus,
  totalLoans,
}: {
  byStatus: StatusCounts;
  totalLoans: number;
}) {
  const navigate = useNavigate();
  const data: Row[] = COVERAGE_STATUSES.map((status) => {
    const count = byStatus[STATUS_META[status].key];
    return {
      status,
      label: STATUS_META[status].label,
      count,
      share: totalLoans > 0 ? count / totalLoans : 0,
    };
  });

  return (
    <ChartCard
      title="Loans by coverage status"
      description="Worst finding across each loan's required coverages. Select a bar to see those loans."
      testId="status-breakdown"
      chart={
        <div style={{ height: HEIGHT }}>
          <ResponsiveContainer
            width="100%"
            height="100%"
            initialDimension={{ width: 520, height: HEIGHT }}
          >
            <BarChart
              data={data}
              layout="vertical"
              margin={{ top: 0, right: 48, bottom: 0, left: 0 }}
              barCategoryGap={10}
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
                dataKey="label"
                width={104}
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
                      title={row.label}
                      rows={[
                        {
                          key: 'count',
                          color: STATUS_META[row.status].color,
                          label: 'loans',
                          value: formatNumber(row.count),
                        },
                        {
                          key: 'share',
                          color: STATUS_META[row.status].color,
                          label: 'of portfolio',
                          value: formatPercent(row.share),
                        },
                      ]}
                    />
                  );
                }}
              />
              <Bar
                isAnimationActive={ANIMATE}
                dataKey="count"
                barSize={22}
                radius={[0, 4, 4, 0]}
                className="cursor-pointer"
                shape={(props: BarShapeProps) => {
                  const row = props.payload as Row | undefined;
                  return (
                    <Rectangle {...props} fill={row ? STATUS_META[row.status].color : props.fill} />
                  );
                }}
                onClick={(entry) => {
                  const row = entry.payload as Row | undefined;
                  if (row) void navigate(`/loans?status=${row.status}`);
                }}
              >
                <LabelList
                  dataKey="count"
                  position="right"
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
          caption="Loans by coverage status"
          headers={['Status', 'Loans', 'Share']}
          rows={data.map((r) => [r.label, formatNumber(r.count), formatPercent(r.share)])}
        />
      }
    />
  );
}
