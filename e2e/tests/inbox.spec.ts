import { existsSync, mkdirSync, readdirSync, renameSync, writeFileSync } from 'node:fs';
import path from 'node:path';
import { expect, test } from '@playwright/test';
import { ACB_SAMPLE_ROWS, uniqueAcbSample, type ImportBatch, type Paged } from './support';

/**
 * The SFTP-drop integration: a file written into the inbox folder the API container watches is
 * imported without any HTTP call. Needs the host path of that folder (./inbox in docker compose).
 */
const inboxDir = process.env.E2E_INBOX_DIR;

test('a file dropped into the inbox folder is imported and moved to processed/', async ({
  request,
}) => {
  // eslint-disable-next-line playwright/no-skipped-test -- needs filesystem access to the stack's inbox
  test.skip(!inboxDir, 'Set E2E_INBOX_DIR to the host path of the API inbox (e.g. ../inbox).');
  test.setTimeout(60_000);
  const folder = path.join(inboxDir ?? '', 'ACB');
  mkdirSync(folder, { recursive: true });
  const name = `ACB_inbox_e2e_${String(Date.now())}.csv`;
  const dropped = path.join(folder, name);

  // Write under a dot-name (ignored by the watcher), then rename: how SFTP drops should be done.
  const temp = path.join(folder, `.${name}.part`);
  writeFileSync(temp, uniqueAcbSample());
  renameSync(temp, dropped);

  let batch: ImportBatch | undefined;
  await expect
    .poll(
      async () => {
        const page = (await (
          await request.get('/api/imports?pageSize=50')
        ).json()) as Paged<ImportBatch>;
        batch = page.items.find((b) => b.fileName === name);
        return batch?.status;
      },
      { message: 'waiting for the inbox watcher to import the file', timeout: 45_000 },
    )
    .toBe('CompletedWithErrors');

  expect(batch?.totalRows).toBe(ACB_SAMPLE_ROWS);
  await expect.poll(() => existsSync(dropped)).toBe(false);
  expect(readdirSync(path.join(folder, 'processed')).some((f) => f.endsWith(`_${name}`))).toBe(
    true,
  );
});
