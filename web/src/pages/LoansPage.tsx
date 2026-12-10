import { ArrowDown, ArrowUp, ArrowUpDown, Search, X } from 'lucide-react';
import { useEffect, useRef, useState } from 'react';
import { Link, useSearchParams } from 'react-router';
import { useLenders, useLoans } from '../api/queries';
import { COVERAGE_STATUSES, type LoanQuery, type LoanSortField, type LpiStage } from '../api/types';
import { LpiBadge, StatusBadge, StatusIcon } from '../components/Badges';
import { Card } from '../components/Card';
import { PageHeader } from '../components/PageHeader';
import { Pagination } from '../components/Pagination';
import { EmptyState, ErrorState, LoadingState } from '../components/States';
import { useDebouncedValue } from '../hooks/useDebouncedValue';
import {
  formatCurrency,
  formatDate,
  formatDaysLapsed,
  formatDaysUntil,
  formatNumber,
} from '../lib/format';
import { hasFilters, PAGE_SIZES, parseLoanQuery, toSearchParams } from '../lib/loanQuery';
import { LPI_META, STATUS_META } from '../lib/status';

const DEFAULT_SORT = '-daysLapsed';
const controlClass =
  'h-9 rounded-md border border-line bg-white px-2.5 text-sm text-ink shadow-xs focus:border-accent focus:outline-none focus:ring-2 focus:ring-accent/20';

function SortHeader({
  field,
  label,
  query,
  onSort,
  align = 'left',
}: {
  field: LoanSortField;
  label: string;
  query: LoanQuery;
  onSort: (field: LoanSortField) => void;
  align?: 'left' | 'right';
}) {
  const sort = query.sort ?? DEFAULT_SORT;
  const active = sort.replace(/^-/, '') === field;
  const desc = sort.startsWith('-');
  const Icon = !active ? ArrowUpDown : desc ? ArrowDown : ArrowUp;
  return (
    <th
      scope="col"
      aria-sort={active ? (desc ? 'descending' : 'ascending') : 'none'}
      className={`text-ink-muted px-4 py-2.5 text-xs font-medium whitespace-nowrap ${align === 'right' ? 'text-right' : 'text-left'}`}
    >
      <button
        type="button"
        onClick={() => {
          onSort(field);
        }}
        className={`hover:text-ink inline-flex items-center gap-1 rounded ${active ? 'text-ink' : ''}`}
      >
        {label}
        <Icon className={`size-3.5 ${active ? '' : 'opacity-40'}`} aria-hidden />
      </button>
    </th>
  );
}

export function LoansPage() {
  const [searchParams, setSearchParams] = useSearchParams();
  const query = parseLoanQuery(searchParams);
  const loans = useLoans(query);
  const lenders = useLenders();

  const [searchText, setSearchText] = useState(query.search ?? '');
  const debouncedSearch = useDebouncedValue(searchText.trim(), 300);

  const update = (patch: Partial<LoanQuery>, resetPage = true) => {
    const next: LoanQuery = { ...query, ...patch };
    if (resetPage) next.page = 1;
    setSearchParams(toSearchParams(next), { replace: resetPage });
  };

  // Push the debounced search box into the URL (and therefore the query). Only react to the box
  // changing, so back/forward navigation to another search is not overwritten.
  const lastPushedSearch = useRef(debouncedSearch);
  useEffect(() => {
    if (debouncedSearch === lastPushedSearch.current) return;
    lastPushedSearch.current = debouncedSearch;
    if (debouncedSearch === (searchParams.get('search') ?? '')) return;
    const next = parseLoanQuery(searchParams);
    next.search = debouncedSearch || undefined;
    next.page = 1;
    setSearchParams(toSearchParams(next), { replace: true });
  }, [debouncedSearch, searchParams, setSearchParams]);

  const toggleStatus = (status: (typeof COVERAGE_STATUSES)[number]) => {
    const current = query.status ?? [];
    const next = current.includes(status)
      ? current.filter((s) => s !== status)
      : [...current, status];
    update({ status: next.length > 0 ? next : undefined });
  };

  const onSort = (field: LoanSortField) => {
    const sort = query.sort ?? DEFAULT_SORT;
    const active = sort.replace(/^-/, '') === field;
    // First click: the most useful direction for the column; second click flips it.
    const firstDesc = field === 'daysLapsed' || field === 'principalBalance';
    const desc = active ? !sort.startsWith('-') : firstDesc;
    update({ sort: desc ? `-${field}` : field });
  };

  const clearFilters = () => {
    setSearchText('');
    setSearchParams(toSearchParams({ sort: query.sort, pageSize: query.pageSize }), {
      replace: true,
    });
  };

  const th = 'px-4 py-2.5 text-left text-xs font-medium whitespace-nowrap text-ink-muted';
  const td = 'px-4 py-3 whitespace-nowrap';

  return (
    <>
      <PageHeader
        title="Loans"
        description="Filter the portfolio by coverage status, LPI stage and lender."
      />

      <Card bodyClassName="" className="overflow-hidden">
        <div
          className="border-line space-y-3 border-b px-4 py-4"
          role="search"
          aria-label="Loan filters"
        >
          <div className="flex flex-wrap items-end gap-3">
            <div className="relative min-w-56 flex-1">
              <label
                htmlFor="loan-search"
                className="text-ink-muted mb-1 block text-xs font-medium"
              >
                Search
              </label>
              <Search
                className="pointer-events-none absolute bottom-2.5 left-2.5 size-4 text-slate-400"
                aria-hidden
              />
              <input
                id="loan-search"
                type="search"
                value={searchText}
                onChange={(e) => {
                  setSearchText(e.target.value);
                }}
                placeholder="Loan number or borrower name"
                className={`${controlClass} w-full pl-8`}
                autoComplete="off"
              />
            </div>
            <div>
              <label htmlFor="lpi-stage" className="text-ink-muted mb-1 block text-xs font-medium">
                LPI stage
              </label>
              <select
                id="lpi-stage"
                className={controlClass}
                value={query.lpiStage ?? ''}
                onChange={(e) => {
                  update({ lpiStage: (e.target.value || undefined) as LpiStage | undefined });
                }}
              >
                <option value="">All stages</option>
                <option value="FirstNotice">{LPI_META.FirstNotice.label}</option>
                <option value="SecondNotice">{LPI_META.SecondNotice.label}</option>
                <option value="ForcePlace">{LPI_META.ForcePlace.label}</option>
                <option value="None">No LPI action</option>
              </select>
            </div>
            <div>
              <label htmlFor="lender" className="text-ink-muted mb-1 block text-xs font-medium">
                Lender
              </label>
              <select
                id="lender"
                className={controlClass}
                value={query.lender ?? ''}
                onChange={(e) => {
                  update({ lender: e.target.value || undefined });
                }}
              >
                <option value="">All lenders</option>
                {lenders.data?.map((l) => (
                  <option key={l.code} value={l.code}>
                    {l.name} ({l.code})
                  </option>
                ))}
              </select>
            </div>
            {hasFilters(query) && (
              <button
                type="button"
                onClick={clearFilters}
                className="text-ink-muted hover:text-ink inline-flex h-9 items-center gap-1 rounded-md px-2.5 text-sm font-medium hover:bg-slate-100"
              >
                <X className="size-4" aria-hidden /> Clear filters
              </button>
            )}
          </div>

          <fieldset>
            <legend className="text-ink-muted mb-1.5 text-xs font-medium">Coverage status</legend>
            <div className="flex flex-wrap gap-2">
              {COVERAGE_STATUSES.map((status) => {
                const selected = query.status?.includes(status) ?? false;
                return (
                  <button
                    key={status}
                    type="button"
                    aria-pressed={selected}
                    onClick={() => {
                      toggleStatus(status);
                    }}
                    className={`inline-flex items-center gap-1.5 rounded-full border px-3 py-1 text-sm transition-colors ${
                      selected
                        ? 'border-navy-800 bg-navy-800 text-white'
                        : 'border-line text-ink bg-white hover:bg-slate-50'
                    }`}
                  >
                    <span className={selected ? 'rounded-full bg-white p-0.5' : ''}>
                      <StatusIcon status={status} />
                    </span>
                    {STATUS_META[status].label}
                  </button>
                );
              })}
            </div>
          </fieldset>
        </div>

        {loans.isPending ? (
          <LoadingState label="Loading loans…" />
        ) : loans.isError ? (
          <ErrorState
            error={loans.error}
            title="Could not load loans"
            onRetry={() => void loans.refetch()}
          />
        ) : loans.data.items.length === 0 ? (
          <EmptyState title="No loans match these filters">
            {hasFilters(query)
              ? 'Try removing a filter or searching for something else.'
              : 'Import a lender file to get started.'}
          </EmptyState>
        ) : (
          <>
            <div
              className={`overflow-x-auto transition-opacity ${loans.isPlaceholderData ? 'opacity-60' : ''}`}
              aria-busy={loans.isFetching}
            >
              <table className="w-full text-sm" data-testid="loans-table">
                <caption className="sr-only">
                  Loans, {formatNumber(loans.data.totalCount)} results
                </caption>
                <thead className="border-line border-b bg-slate-50/70">
                  <tr>
                    <SortHeader field="loanNumber" label="Loan" query={query} onSort={onSort} />
                    <th scope="col" className={th}>
                      Borrower
                    </th>
                    <th scope="col" className={th}>
                      Property
                    </th>
                    <SortHeader
                      field="principalBalance"
                      label="Principal"
                      query={query}
                      onSort={onSort}
                      align="right"
                    />
                    <th scope="col" className={th}>
                      Status
                    </th>
                    <th scope="col" className={th}>
                      LPI stage
                    </th>
                    <SortHeader
                      field="daysLapsed"
                      label="Days lapsed"
                      query={query}
                      onSort={onSort}
                      align="right"
                    />
                    <SortHeader
                      field="coverageEndsOn"
                      label="Coverage ends"
                      query={query}
                      onSort={onSort}
                    />
                  </tr>
                </thead>
                <tbody className="divide-line divide-y">
                  {loans.data.items.map((loan) => (
                    <tr
                      key={loan.id}
                      className="hover:bg-slate-50/70"
                      data-testid="loan-row"
                      data-loan-id={loan.id}
                    >
                      <td className={td}>
                        <Link
                          to={`/loans/${loan.id}`}
                          className="text-accent font-medium hover:underline"
                        >
                          {loan.loanNumber}
                        </Link>
                        <div className="text-ink-muted text-xs">{loan.lenderCode}</div>
                      </td>
                      <td className={td}>{loan.borrowerName}</td>
                      <td className={td}>
                        {loan.propertyCity}, {loan.propertyState}
                        {loan.floodZone && (
                          <div className="text-ink-muted text-xs">Flood zone {loan.floodZone}</div>
                        )}
                      </td>
                      <td className={`${td} tabular text-right`}>
                        {formatCurrency(loan.principalBalance)}
                      </td>
                      <td className={td}>
                        <StatusBadge status={loan.status} />
                        {loan.reason && loan.status !== 'Compliant' && (
                          <div
                            className="text-ink-muted mt-1 max-w-64 truncate text-xs"
                            title={loan.reason}
                          >
                            {loan.reason}
                          </div>
                        )}
                      </td>
                      <td className={td}>
                        <LpiBadge stage={loan.lpiStage} />
                      </td>
                      <td className={`${td} tabular text-right`}>
                        {loan.daysLapsed !== null ? (
                          <span className="text-status-lapsed font-medium">
                            {formatDaysLapsed(loan.daysLapsed)}
                          </span>
                        ) : (
                          <span className="text-ink-muted">—</span>
                        )}
                      </td>
                      <td className={td}>
                        {loan.coverageEndsOn ? (
                          <>
                            <div className="tabular">{formatDate(loan.coverageEndsOn)}</div>
                            <div
                              className={`text-xs ${loan.daysUntilExpiration !== null && loan.daysUntilExpiration <= 30 ? 'font-medium text-amber-800' : 'text-ink-muted'}`}
                            >
                              {loan.daysUntilExpiration !== null
                                ? formatDaysUntil(loan.daysUntilExpiration)
                                : loan.lapsedSince
                                  ? `Lapsed since ${formatDate(loan.lapsedSince)}`
                                  : ''}
                            </div>
                          </>
                        ) : (
                          <span className="text-ink-muted">—</span>
                        )}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            <div className="border-line flex flex-wrap items-center justify-between border-t">
              <Pagination
                page={loans.data.page}
                pageSize={loans.data.pageSize}
                totalCount={loans.data.totalCount}
                label="loans"
                onPageChange={(page) => {
                  update({ page }, false);
                }}
              />
              <label className="text-ink-muted flex items-center gap-2 px-5 py-3 text-sm">
                Rows per page
                <select
                  className={controlClass}
                  value={query.pageSize}
                  onChange={(e) => {
                    update({ pageSize: Number(e.target.value) });
                  }}
                >
                  {PAGE_SIZES.map((n) => (
                    <option key={n} value={n}>
                      {n}
                    </option>
                  ))}
                </select>
              </label>
            </div>
          </>
        )}
      </Card>
    </>
  );
}
