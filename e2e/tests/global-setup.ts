import { request, type FullConfig } from '@playwright/test';
import { readSample, uploadFile } from './support';

const SAMPLES: [lenderCode: string, file: string][] = [
  ['ACB', 'ACB_portfolio_20261201.csv'],
  ['HCFCU', 'HCFCU_loans_2026-12-01.json'],
  ['GCS', 'GCS_PORTFOLIO_20261201.xml'],
];

/**
 * Waits for the stack to be healthy, then makes sure the three sample files are imported, so every
 * spec can run on its own (re-runs get 200 Duplicate, which is fine).
 */
export default async function globalSetup(config: FullConfig) {
  const baseURL = config.projects[0]?.use.baseURL;
  const api = await request.newContext({ baseURL });
  try {
    const deadline = Date.now() + 120_000;
    for (;;) {
      const health = await api.get('/health').catch(() => null);
      if (health?.ok()) break;
      if (Date.now() > deadline) {
        throw new Error(
          `The stack at ${String(baseURL)} is not healthy (GET /health). Start it with: docker compose up -d --build --wait`,
        );
      }
      await new Promise((resolve) => setTimeout(resolve, 2_000));
    }

    for (const [lenderCode, file] of SAMPLES) {
      await uploadFile(api, lenderCode, file, readSample(file));
    }
  } finally {
    await api.dispose();
  }
}
