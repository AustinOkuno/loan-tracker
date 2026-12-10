import {
  COVERAGE_STATUSES,
  LOAN_SORTS,
  LPI_STAGES,
  type CoverageStatus,
  type LoanQuery,
  type LoanSort,
  type LpiStage,
} from '../api/types';

export const PAGE_SIZES = [25, 50, 100] as const;
export const DEFAULT_PAGE_SIZE = 25;

function isStatus(v: string): v is CoverageStatus {
  return (COVERAGE_STATUSES as readonly string[]).includes(v);
}
function isStage(v: string): v is LpiStage {
  return (LPI_STAGES as readonly string[]).includes(v);
}
function isSort(v: string): v is LoanSort {
  return (LOAN_SORTS as readonly string[]).includes(v.replace(/^-/, ''));
}
function positiveInt(v: string | null, fallback: number): number {
  const n = Number(v);
  return Number.isInteger(n) && n > 0 ? n : fallback;
}

/** Reads the loans page state from the URL, dropping anything the API would not accept. */
export function parseLoanQuery(params: URLSearchParams): LoanQuery {
  const query: LoanQuery = {
    page: positiveInt(params.get('page'), 1),
    pageSize: Math.min(positiveInt(params.get('pageSize'), DEFAULT_PAGE_SIZE), 200),
  };
  const statuses = params.getAll('status').filter(isStatus);
  if (statuses.length > 0) query.status = statuses;
  const stage = params.get('lpiStage');
  if (stage && isStage(stage)) query.lpiStage = stage;
  const lender = params.get('lender');
  if (lender) query.lender = lender;
  const search = params.get('search')?.trim();
  if (search) query.search = search;
  const sort = params.get('sort');
  if (sort && isSort(sort)) query.sort = sort;
  return query;
}

/** Inverse of parseLoanQuery; defaults are omitted to keep URLs short and shareable. */
export function toSearchParams(query: LoanQuery): URLSearchParams {
  const params = new URLSearchParams();
  for (const s of query.status ?? []) params.append('status', s);
  if (query.lpiStage) params.set('lpiStage', query.lpiStage);
  if (query.lender) params.set('lender', query.lender);
  if (query.search) params.set('search', query.search);
  if (query.sort) params.set('sort', query.sort);
  if (query.page && query.page > 1) params.set('page', String(query.page));
  if (query.pageSize && query.pageSize !== DEFAULT_PAGE_SIZE)
    params.set('pageSize', String(query.pageSize));
  return params;
}

export function hasFilters(query: LoanQuery): boolean {
  return (query.status?.length ?? 0) > 0 || !!query.lpiStage || !!query.lender || !!query.search;
}
