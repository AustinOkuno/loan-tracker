import { ChevronLeft, ChevronRight } from 'lucide-react';
import { formatNumber } from '../lib/format';

interface PaginationProps {
  page: number;
  pageSize: number;
  totalCount: number;
  onPageChange: (page: number) => void;
  label?: string;
}

export function Pagination({
  page,
  pageSize,
  totalCount,
  onPageChange,
  label = 'results',
}: PaginationProps) {
  const pageCount = Math.max(1, Math.ceil(totalCount / pageSize));
  const first = totalCount === 0 ? 0 : (page - 1) * pageSize + 1;
  const last = Math.min(page * pageSize, totalCount);
  const button =
    'inline-flex items-center gap-1 rounded-md border border-line bg-white px-2.5 py-1.5 text-sm font-medium text-ink hover:bg-slate-50 disabled:cursor-not-allowed disabled:opacity-40 disabled:hover:bg-white';

  return (
    <nav
      aria-label="Pagination"
      className="text-ink-muted flex flex-wrap items-center justify-between gap-3 px-5 py-3 text-sm"
    >
      <p className="tabular">
        Showing <span className="text-ink font-medium">{formatNumber(first)}</span>–
        <span className="text-ink font-medium">{formatNumber(last)}</span> of{' '}
        <span className="text-ink font-medium">{formatNumber(totalCount)}</span> {label}
      </p>
      <div className="flex items-center gap-2">
        <button
          type="button"
          className={button}
          disabled={page <= 1}
          onClick={() => {
            onPageChange(page - 1);
          }}
        >
          <ChevronLeft className="size-4" aria-hidden /> Previous
        </button>
        <span className="tabular">
          Page {formatNumber(page)} of {formatNumber(pageCount)}
        </span>
        <button
          type="button"
          className={button}
          disabled={page >= pageCount}
          onClick={() => {
            onPageChange(page + 1);
          }}
        >
          Next <ChevronRight className="size-4" aria-hidden />
        </button>
      </div>
    </nav>
  );
}
