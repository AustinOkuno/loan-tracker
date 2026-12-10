import { http, HttpResponse } from 'msw';
import { server } from '../mocks/server';
import { ApiError, apiFetch, buildUrl } from './client';

describe('api client', () => {
  it('repeats array params and skips empty values', () => {
    const url = new URL(
      buildUrl('/api/loans', {
        status: ['Lapsed', 'Missing'],
        search: '',
        lender: undefined,
        page: 2,
      }),
    );
    expect(url.pathname).toBe('/api/loans');
    expect(url.searchParams.getAll('status')).toEqual(['Lapsed', 'Missing']);
    expect(url.searchParams.has('search')).toBe(false);
    expect(url.searchParams.get('page')).toBe('2');
  });

  it('turns problem details into an ApiError with the detail as message', async () => {
    server.use(
      http.get('*/api/lenders', () =>
        HttpResponse.json(
          { title: 'Bad Request', status: 400, detail: 'Unknown lender' },
          { status: 400, headers: { 'Content-Type': 'application/problem+json' } },
        ),
      ),
    );
    const error = await apiFetch('/api/lenders').catch((e: unknown) => e);
    expect(error).toBeInstanceOf(ApiError);
    expect((error as ApiError).status).toBe(400);
    expect((error as ApiError).message).toBe('Unknown lender');
  });

  it('prefers validation errors from the problem errors map', async () => {
    server.use(
      http.get('*/api/lenders', () =>
        HttpResponse.json(
          {
            title: 'One or more validation errors occurred.',
            errors: { file: ['File is empty.'] },
          },
          { status: 400, headers: { 'Content-Type': 'application/problem+json' } },
        ),
      ),
    );
    await expect(apiFetch('/api/lenders')).rejects.toThrow('File is empty.');
  });
});
