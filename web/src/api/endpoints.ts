import { apiFetch } from './client';
import type {
  DashboardSummary,
  ImportBatch,
  ImportError,
  Lender,
  LoanDetail,
  LoanQuery,
  LoanSummary,
  Paged,
} from './types';

export const api = {
  dashboardSummary: (signal?: AbortSignal) =>
    apiFetch<DashboardSummary>('/api/dashboard/summary', { signal }),

  loans: (query: LoanQuery, signal?: AbortSignal) =>
    apiFetch<Paged<LoanSummary>>('/api/loans', { query: { ...query }, signal }),

  loan: (id: number, signal?: AbortSignal) => apiFetch<LoanDetail>(`/api/loans/${id}`, { signal }),

  lenders: (signal?: AbortSignal) => apiFetch<Lender[]>('/api/lenders', { signal }),

  imports: (page: number, pageSize: number, signal?: AbortSignal) =>
    apiFetch<Paged<ImportBatch>>('/api/imports', { query: { page, pageSize }, signal }),

  importBatch: (id: number, signal?: AbortSignal) =>
    apiFetch<ImportBatch>(`/api/imports/${id}`, { signal }),

  importErrors: (
    id: number,
    query: { code?: string; page?: number; pageSize?: number },
    signal?: AbortSignal,
  ) => apiFetch<Paged<ImportError>>(`/api/imports/${id}/errors`, { query, signal }),

  /** 201 for a new batch, 200 with status "Duplicate" for a re-sent file; both return ImportBatch. */
  uploadImport: (lenderCode: string, file: File) => {
    const form = new FormData();
    form.append('lenderCode', lenderCode);
    form.append('file', file, file.name);
    return apiFetch<ImportBatch>('/api/imports', { method: 'POST', body: form });
  },
};

/** Largest page the API allows (docs/API.md: pageSize max 200). */
export const MAX_PAGE_SIZE = 200;

/** Fetches every error row of a batch (optionally for one code), page by page. */
export async function fetchAllImportErrors(id: number, code?: string): Promise<ImportError[]> {
  const all: ImportError[] = [];
  for (let page = 1; ; page++) {
    const result = await api.importErrors(id, { code, page, pageSize: MAX_PAGE_SIZE });
    all.push(...result.items);
    if (result.items.length === 0 || all.length >= result.totalCount) return all;
  }
}
