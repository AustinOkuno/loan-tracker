import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api } from './endpoints';
import type { LoanQuery } from './types';

export const queryKeys = {
  dashboard: ['dashboard'] as const,
  loans: (query: LoanQuery) => ['loans', query] as const,
  loan: (id: number) => ['loan', id] as const,
  lenders: ['lenders'] as const,
  imports: (page: number, pageSize: number) => ['imports', page, pageSize] as const,
  importBatch: (id: number) => ['import', id] as const,
  importErrors: (id: number, code: string | undefined, page: number, pageSize: number) =>
    ['import', id, 'errors', code ?? null, page, pageSize] as const,
};

export function useDashboardSummary() {
  return useQuery({
    queryKey: queryKeys.dashboard,
    queryFn: ({ signal }) => api.dashboardSummary(signal),
  });
}

export function useLoans(query: LoanQuery) {
  return useQuery({
    queryKey: queryKeys.loans(query),
    queryFn: ({ signal }) => api.loans(query, signal),
    placeholderData: keepPreviousData,
  });
}

export function useLoan(id: number) {
  return useQuery({
    queryKey: queryKeys.loan(id),
    queryFn: ({ signal }) => api.loan(id, signal),
    enabled: Number.isInteger(id) && id > 0,
  });
}

export function useLenders() {
  return useQuery({
    queryKey: queryKeys.lenders,
    queryFn: ({ signal }) => api.lenders(signal),
    staleTime: 5 * 60_000,
  });
}

export function useImports(page: number, pageSize: number) {
  return useQuery({
    queryKey: queryKeys.imports(page, pageSize),
    queryFn: ({ signal }) => api.imports(page, pageSize, signal),
    placeholderData: keepPreviousData,
  });
}

export function useImportBatch(id: number) {
  return useQuery({
    queryKey: queryKeys.importBatch(id),
    queryFn: ({ signal }) => api.importBatch(id, signal),
    enabled: Number.isInteger(id) && id > 0,
  });
}

export function useImportErrors(
  id: number,
  code: string | undefined,
  page: number,
  pageSize: number,
) {
  return useQuery({
    queryKey: queryKeys.importErrors(id, code, page, pageSize),
    queryFn: ({ signal }) => api.importErrors(id, { code, page, pageSize }, signal),
    enabled: Number.isInteger(id) && id > 0,
    placeholderData: keepPreviousData,
  });
}

export function useUploadImport() {
  const client = useQueryClient();
  return useMutation({
    mutationFn: ({ lenderCode, file }: { lenderCode: string; file: File }) =>
      api.uploadImport(lenderCode, file),
    onSuccess: async () => {
      // A new batch changes import history, dashboard figures, loans and lender counts.
      await client.invalidateQueries();
    },
  });
}
