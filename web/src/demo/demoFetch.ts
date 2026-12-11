import { getResponse } from 'msw';
import { handlers } from '../mocks/handlers';

/**
 * The static live demo has no backend: requests are answered in the page by the same MSW handlers
 * the tests use, without a service worker (so it works from any sub-path, e.g. GitHub Pages).
 */
export async function demoFetch(input: string, init: RequestInit): Promise<Response> {
  const request = new Request(input, init);
  const response = await getResponse(handlers, request);
  return (
    response ??
    new Response(JSON.stringify({ title: 'Not Found', status: 404 }), {
      status: 404,
      headers: { 'Content-Type': 'application/problem+json' },
    })
  );
}
