import '@testing-library/jest-dom/vitest';
import { cleanup } from '@testing-library/react';
import { server } from '../mocks/server';

beforeAll(async () => {
  server.listen({ onUnhandledFrame: 'error' });
  await preserveMultipartFileNames();
});
afterEach(() => {
  cleanup();
  server.resetHandlers();
});
afterAll(() => {
  server.close();
});

// jsdom has no layout engine; Recharts' ResponsiveContainer only needs the observer to exist.
class ResizeObserverStub {
  observe = vi.fn();
  unobserve = vi.fn();
  disconnect = vi.fn();
}
if (!('ResizeObserver' in globalThis)) {
  Object.assign(globalThis, { ResizeObserver: ResizeObserverStub });
}

/**
 * Vitest converts jsdom FormData to Node's for fetch, but turns each File into a bare Blob, so
 * multipart uploads arrive named "blob". Re-encode file entries as Node Blobs with an explicit file name (keeping the name)
 * before the request reaches MSW. Installed after server.listen() so it wraps MSW's fetch.
 */
async function preserveMultipartFileNames() {
  const NodeFormData = (
    await new Response('', {
      headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
    }).formData()
  ).constructor as typeof FormData;
  const NodeBlob = (await new Response('').blob()).constructor as typeof Blob;
  const mswFetch = globalThis.fetch;
  globalThis.fetch = async (input, init) => {
    const body = init?.body;
    if (body instanceof FormData) {
      const converted = new NodeFormData();
      for (const [key, value] of body.entries()) {
        if (typeof value === 'string') converted.append(key, value);
        else
          converted.append(
            key,
            new NodeBlob([await value.arrayBuffer()], { type: value.type }),
            value.name,
          );
      }
      return mswFetch(input, { ...init, body: converted });
    }
    return mswFetch(input, init);
  };
}
