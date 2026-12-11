import { expect, test } from '@playwright/test';

test('GET /health through nginx reports the API and database as healthy', async ({ request }) => {
  const response = await request.get('/health');

  expect(response.status()).toBe(200);
  expect(await response.json()).toEqual({ status: 'ok', database: 'ok' });
});

test('client-side routes are served by the SPA fallback', async ({ request }) => {
  const response = await request.get('/loans/123456789');

  expect(response.status()).toBe(200);
  expect(response.headers()['content-type']).toContain('text/html');
});
