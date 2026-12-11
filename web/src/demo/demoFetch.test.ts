import { describe, expect, it } from 'vitest';
import type { ImportBatch } from '../api/types';
import { demoFetch } from './demoFetch';

// A hand-built multipart body: under Vitest, jsdom's File loses its name when copied into a Request
// (see src/test/setup.ts). Real browsers keep it; the Playwright run covers that path.
function upload(lenderCode: string, fileName: string, content = 'LOAN_NO\nA-1\n') {
  const boundary = 'demo-boundary';
  const body = [
    `--${boundary}`,
    'Content-Disposition: form-data; name="lenderCode"',
    '',
    lenderCode,
    `--${boundary}`,
    `Content-Disposition: form-data; name="file"; filename="${fileName}"`,
    'Content-Type: application/octet-stream',
    '',
    content,
    `--${boundary}--`,
    '',
  ].join('\r\n');
  return demoFetch('http://localhost/api/imports', {
    method: 'POST',
    body,
    headers: { 'Content-Type': `multipart/form-data; boundary=${boundary}` },
  });
}

describe('demoFetch (static live demo backend)', () => {
  it('answers API reads in the page without a network or service worker', async () => {
    const response = await demoFetch('http://localhost/api/lenders', { method: 'GET' });
    expect(response.ok).toBe(true);
    const lenders = (await response.json()) as { code: string }[];
    expect(lenders.map((l) => l.code)).toEqual(['ACB', 'HCFCU', 'GCS']);
  });

  it('returns the real engine results for a repo sample file, then Duplicate on a re-send', async () => {
    const first = (await (await upload('GCS', 'GCS_PORTFOLIO_20261201.xml')).json()) as ImportBatch;
    expect(first.status).toBe('CompletedWithErrors');
    expect(first.totalRows).toBe(10);
    expect(first.rejectedRows).toBe(5);

    const errors = (await (
      await demoFetch(`http://localhost/api/imports/${first.id}/errors`, { method: 'GET' })
    ).json()) as { totalCount: number };
    expect(errors.totalCount).toBeGreaterThanOrEqual(first.rejectedRows);

    const again = (await (await upload('GCS', 'GCS_PORTFOLIO_20261201.xml')).json()) as ImportBatch;
    expect(again.status).toBe('Duplicate');
    expect(again.duplicateOfBatchId).toBe(first.id);
  });

  it('answers unknown paths with 404 problem details', async () => {
    const response = await demoFetch('http://localhost/api/nope', { method: 'GET' });
    expect(response.status).toBe(404);
  });
});
