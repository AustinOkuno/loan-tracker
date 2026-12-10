import { ApiError } from '../api/client';

/** A user-facing message for any thrown value: problem details first, then network failures. */
export function errorMessage(error: unknown): string {
  if (error instanceof ApiError) return error.message;
  if (error instanceof TypeError)
    return 'Could not reach the API. Check that the backend is running.';
  if (error instanceof Error) return error.message;
  return 'Something went wrong.';
}
