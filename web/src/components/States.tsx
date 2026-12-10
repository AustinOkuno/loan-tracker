import { AlertTriangle, Inbox, Loader2, RotateCw } from 'lucide-react';
import type { ReactNode } from 'react';
import { ApiError } from '../api/client';

export function LoadingState({
  label = 'Loading…',
  className = '',
}: {
  label?: string;
  className?: string;
}) {
  return (
    <div
      role="status"
      aria-live="polite"
      className={`text-ink-muted flex items-center justify-center gap-2 py-12 text-sm ${className}`}
    >
      <Loader2 className="size-4 animate-spin" aria-hidden />
      <span>{label}</span>
    </div>
  );
}

export function errorMessage(error: unknown): string {
  if (error instanceof ApiError) return error.message;
  if (error instanceof TypeError)
    return 'Could not reach the API. Check that the backend is running.';
  if (error instanceof Error) return error.message;
  return 'Something went wrong.';
}

export function ErrorState({
  error,
  title = 'Could not load data',
  onRetry,
  className = '',
}: {
  error: unknown;
  title?: string;
  onRetry?: () => void;
  className?: string;
}) {
  return (
    <div
      role="alert"
      className={`flex flex-col items-center gap-3 px-6 py-10 text-center ${className}`}
    >
      <AlertTriangle className="text-status-lapsed size-6" aria-hidden />
      <div>
        <p className="text-ink font-medium">{title}</p>
        <p className="text-ink-muted mt-1 text-sm">{errorMessage(error)}</p>
      </div>
      {onRetry && (
        <button
          type="button"
          onClick={onRetry}
          className="border-line inline-flex items-center gap-1.5 rounded-md border bg-white px-3 py-1.5 text-sm font-medium hover:bg-slate-50"
        >
          <RotateCw className="size-3.5" aria-hidden /> Try again
        </button>
      )}
    </div>
  );
}

export function EmptyState({
  title,
  children,
  icon,
}: {
  title: string;
  children?: ReactNode;
  icon?: ReactNode;
}) {
  return (
    <div className="flex flex-col items-center gap-2 px-6 py-12 text-center">
      {icon ?? <Inbox className="size-6 text-slate-400" aria-hidden />}
      <p className="text-ink font-medium">{title}</p>
      {children !== undefined && <div className="text-ink-muted max-w-md text-sm">{children}</div>}
    </div>
  );
}
