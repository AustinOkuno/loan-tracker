import type { ProblemDetails } from './types';

/**
 * Base URL for API calls. Empty means same origin (the dev server and nginx both proxy /api).
 * Set VITE_API_BASE_URL at build time to call an API on another origin.
 */
const API_BASE_URL = (import.meta.env.VITE_API_BASE_URL ?? '').replace(/\/+$/, '');

export class ApiError extends Error {
  readonly status: number;
  readonly problem: ProblemDetails | null;

  constructor(status: number, problem: ProblemDetails | null, fallback: string) {
    super(problemMessage(problem) ?? fallback);
    this.name = 'ApiError';
    this.status = status;
    this.problem = problem;
  }

  get isNotFound(): boolean {
    return this.status === 404;
  }
}

function problemMessage(problem: ProblemDetails | null): string | null {
  if (!problem) return null;
  const validation = problem.errors ? Object.values(problem.errors).flat() : [];
  if (validation.length > 0) return validation.join(' ');
  return problem.detail ?? problem.title ?? null;
}

type QueryValue = string | number | boolean | null | undefined | readonly (string | number)[];

/** Builds an absolute URL; repeated keys for arrays, empty values skipped. */
export function buildUrl(path: string, query?: Record<string, QueryValue>): string {
  const origin = typeof window === 'undefined' ? 'http://localhost' : window.location.origin;
  const url = new URL(`${API_BASE_URL}${path}`, origin);
  for (const [key, value] of Object.entries(query ?? {})) {
    if (value === undefined || value === null || value === '') continue;
    if (typeof value === 'object') {
      for (const item of value) url.searchParams.append(key, String(item));
    } else {
      url.searchParams.set(key, String(value));
    }
  }
  return url.toString();
}

async function readProblem(response: Response): Promise<ProblemDetails | null> {
  const contentType = response.headers.get('content-type') ?? '';
  if (!contentType.includes('json')) return null;
  try {
    return (await response.json()) as ProblemDetails;
  } catch {
    return null;
  }
}

export interface RequestOptions {
  query?: Record<string, QueryValue>;
  method?: 'GET' | 'POST';
  body?: BodyInit;
  signal?: AbortSignal;
}

/** True in the static live-demo build, which answers API calls in the browser. */
export const IS_DEMO = import.meta.env.VITE_DEMO === 'true';

async function send(url: string, init: RequestInit): Promise<Response> {
  if (IS_DEMO) {
    const { demoFetch } = await import('../demo/demoFetch');
    return demoFetch(url, init);
  }
  return fetch(url, init);
}

export async function apiFetch<T>(path: string, options: RequestOptions = {}): Promise<T> {
  const response = await send(buildUrl(path, options.query), {
    method: options.method ?? 'GET',
    headers: { Accept: 'application/json' },
    body: options.body ?? null,
    signal: options.signal ?? null,
  });

  if (!response.ok) {
    const problem = await readProblem(response);
    throw new ApiError(
      response.status,
      problem,
      `Request failed: ${response.status} ${response.statusText}`.trim(),
    );
  }

  return (await response.json()) as T;
}
