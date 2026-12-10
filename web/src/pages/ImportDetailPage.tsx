import { ArrowLeft, Ban, Download } from 'lucide-react';
import { useState } from 'react';
import { Link, useParams, useSearchParams } from 'react-router';
import { ApiError } from '../api/client';
import { fetchAllImportErrors } from '../api/endpoints';
import { useImportBatch, useImportErrors } from '../api/queries';
import type { ImportBatch } from '../api/types';
import { ErrorCodeBadge, ImportStatusBadge } from '../components/Badges';
import { Card } from '../components/Card';
import { ErrorsByCode, ImportStats } from '../components/ImportStats';
import { Pagination } from '../components/Pagination';
import { EmptyState, ErrorState, LoadingState } from '../components/States';
import { errorMessage } from '../lib/errors';
import { downloadText, ERROR_CSV_COLUMNS, toCsv } from '../lib/csv';
import { formatDateTime, formatNumber } from '../lib/format';

const PAGE_SIZE = 25;

function BackLink() {
  return (
    <Link
      to="/imports"
      className="text-ink-muted hover:text-ink mb-4 inline-flex items-center gap-1 text-sm font-medium"
    >
      <ArrowLeft className="size-4" aria-hidden /> Imports
    </Link>
  );
}

export function ImportDetailPage() {
  const id = Number(useParams().id);
  const batch = useImportBatch(id);

  if (
    !Number.isInteger(id) ||
    id <= 0 ||
    (batch.error instanceof ApiError && batch.error.isNotFound)
  ) {
    return (
      <>
        <BackLink />
        <Card>
          <EmptyState title="Import not found">That import batch does not exist.</EmptyState>
        </Card>
      </>
    );
  }
  if (batch.isPending) return <LoadingState label="Loading import…" />;
  if (batch.isError)
    return (
      <>
        <BackLink />
        <Card>
          <ErrorState
            error={batch.error}
            title="Could not load this import"
            onRetry={() => void batch.refetch()}
          />
        </Card>
      </>
    );
  return <ImportDetailView batch={batch.data} />;
}

function ImportDetailView({ batch }: { batch: ImportBatch }) {
  const [params, setParams] = useSearchParams();
  const code = params.get('code') ?? undefined;
  const page = Math.max(1, Number(params.get('page')) || 1);
  const errors = useImportErrors(batch.id, code, page, PAGE_SIZE);
  const [exporting, setExporting] = useState(false);
  const [exportError, setExportError] = useState<string | null>(null);

  const setFilter = (nextCode: string | undefined, nextPage = 1) => {
    const next = new URLSearchParams();
    if (nextCode) next.set('code', nextCode);
    if (nextPage > 1) next.set('page', String(nextPage));
    setParams(next, { replace: true });
  };

  const exportCsv = async () => {
    setExporting(true);
    setExportError(null);
    try {
      const rows = await fetchAllImportErrors(batch.id, code);
      const base = batch.fileName.replace(/\.[^.]+$/, '');
      downloadText(toCsv(rows, ERROR_CSV_COLUMNS), `${base}_errors${code ? `_${code}` : ''}.csv`);
    } catch (e) {
      setExportError(errorMessage(e));
    } finally {
      setExporting(false);
    }
  };

  const codes = Object.keys(batch.errorsByCode).sort();
  const th = 'px-5 py-2.5 text-left text-xs font-medium whitespace-nowrap text-ink-muted';
  const td = 'px-5 py-3 align-top';

  return (
    <>
      <BackLink />
      <div className="mb-6 flex flex-wrap items-start justify-between gap-4">
        <div className="min-w-0">
          <h1 className="truncate text-2xl font-semibold tracking-tight">{batch.fileName}</h1>
          <p className="text-ink-muted mt-1 text-sm">
            Batch #{batch.id} · {batch.lenderName} ({batch.format.toUpperCase()}) · received{' '}
            {formatDateTime(batch.receivedAt)}
          </p>
        </div>
        <ImportStatusBadge status={batch.status} />
      </div>

      {batch.failureReason && (
        <div
          className="mb-6 flex items-start gap-2 rounded-lg border border-rose-200 bg-rose-50 px-4 py-3 text-sm text-rose-900"
          role="alert"
        >
          <Ban className="mt-0.5 size-4 shrink-0" aria-hidden />
          <div>
            <p className="font-medium">The file could not be read</p>
            <p>{batch.failureReason}</p>
          </div>
        </div>
      )}

      <div className="grid gap-6 xl:grid-cols-[minmax(0,3fr)_minmax(0,2fr)]">
        <Card title="Batch summary" data-testid="import-summary">
          <ImportStats batch={batch} />
        </Card>
        <Card title="Rejections by error code" description="Select a code to filter the report.">
          <ErrorsByCode
            errorsByCode={batch.errorsByCode}
            selected={code}
            onSelect={(c) => {
              setFilter(c);
            }}
          />
        </Card>
      </div>

      <Card
        title="Error report"
        description="Every rejected row with the field, code and raw value, ready to send back to the lender."
        className="mt-6"
        bodyClassName=""
        data-testid="error-report"
        actions={
          <>
            <label className="sr-only" htmlFor="error-code">
              Filter by error code
            </label>
            <select
              id="error-code"
              className="border-line h-9 rounded-md border bg-white px-2.5 text-sm"
              value={code ?? ''}
              onChange={(e) => {
                setFilter(e.target.value || undefined);
              }}
            >
              <option value="">All codes</option>
              {codes.map((c) => (
                <option key={c} value={c}>
                  {c}
                </option>
              ))}
            </select>
            <button
              type="button"
              onClick={() => void exportCsv()}
              disabled={exporting || batch.rejectedRows === 0}
              className="border-line inline-flex h-9 items-center gap-1.5 rounded-md border bg-white px-3 text-sm font-medium hover:bg-slate-50 disabled:cursor-not-allowed disabled:opacity-50"
            >
              <Download className="size-4" aria-hidden />
              {exporting ? 'Preparing CSV…' : 'Download CSV'}
            </button>
          </>
        }
      >
        {exportError && (
          <p
            className="border-line border-b bg-rose-50 px-5 py-2 text-sm text-rose-900"
            role="alert"
          >
            Export failed: {exportError}
          </p>
        )}
        {errors.isPending ? (
          <LoadingState label="Loading errors…" />
        ) : errors.isError ? (
          <ErrorState
            error={errors.error}
            title="Could not load the error report"
            onRetry={() => void errors.refetch()}
          />
        ) : errors.data.items.length === 0 ? (
          <EmptyState title={code ? `No ${code} errors` : 'No rejected rows'}>
            {code
              ? 'Clear the filter to see all errors.'
              : 'Every row in this file passed validation.'}
          </EmptyState>
        ) : (
          <>
            <div className={`overflow-x-auto ${errors.isPlaceholderData ? 'opacity-60' : ''}`}>
              <table className="w-full text-sm" data-testid="errors-table">
                <thead className="border-line border-b bg-slate-50/70">
                  <tr>
                    <th scope="col" className={`${th} text-right`}>
                      Row
                    </th>
                    <th scope="col" className={th}>
                      Loan number
                    </th>
                    <th scope="col" className={th}>
                      Field
                    </th>
                    <th scope="col" className={th}>
                      Code
                    </th>
                    <th scope="col" className={th}>
                      Message
                    </th>
                    <th scope="col" className={th}>
                      Raw value
                    </th>
                  </tr>
                </thead>
                <tbody className="divide-line divide-y">
                  {errors.data.items.map((e) => (
                    <tr key={`${e.rowNumber}-${e.code}-${e.field ?? ''}`} data-testid="error-row">
                      <td className={`${td} tabular text-right`}>{formatNumber(e.rowNumber)}</td>
                      <td className={`${td} whitespace-nowrap`}>
                        {e.loanNumber ?? <span className="text-ink-muted">—</span>}
                      </td>
                      <td className={`${td} font-mono text-xs whitespace-nowrap`}>
                        {e.field ?? '—'}
                      </td>
                      <td className={td}>
                        <ErrorCodeBadge code={e.code} />
                      </td>
                      <td className={`${td} min-w-64`}>{e.message}</td>
                      <td className={`${td} font-mono text-xs`}>
                        {e.rawValue ?? <span className="text-ink-muted">—</span>}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            <div className="border-line border-t">
              <Pagination
                page={errors.data.page}
                pageSize={errors.data.pageSize}
                totalCount={errors.data.totalCount}
                label="errors"
                onPageChange={(p) => {
                  setFilter(code, p);
                }}
              />
            </div>
          </>
        )}
      </Card>
    </>
  );
}
