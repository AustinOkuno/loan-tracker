import { Ban, Copy, Download, Upload, XCircle } from 'lucide-react';
import { useId, useRef, useState, type SubmitEvent } from 'react';
import { Link } from 'react-router';
import { ApiError, IS_DEMO } from '../api/client';
import { useLenders, useUploadImport } from '../api/queries';
import type { ImportBatch } from '../api/types';
import { formatDateTime } from '../lib/format';
import { FORMAT_EXTENSION } from '../lib/status';
import { ImportStatusBadge } from './Badges';
import { ErrorsByCode, ImportStats } from './ImportStats';
import { errorMessage } from '../lib/errors';

const controlClass =
  'block w-full rounded-md border border-line bg-white px-2.5 py-2 text-sm text-ink focus:border-accent focus:outline-none focus:ring-2 focus:ring-accent/20 disabled:bg-slate-50';

function UploadResult({ batch }: { batch: ImportBatch }) {
  return (
    <div
      className="border-line mt-5 rounded-lg border p-4"
      data-testid="import-result"
      aria-live="polite"
    >
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div className="min-w-0">
          <p className="truncate font-medium">{batch.fileName}</p>
          <p className="text-ink-muted text-xs">
            Batch #{batch.id} · {batch.lenderName} ·{' '}
            {formatDateTime(batch.completedAt ?? batch.receivedAt)}
          </p>
        </div>
        <ImportStatusBadge status={batch.status} />
      </div>

      {batch.status === 'Duplicate' && (
        <p
          className="mt-3 flex items-start gap-2 rounded-md bg-slate-50 px-3 py-2 text-sm"
          role="status"
          data-testid="duplicate-notice"
        >
          <Copy className="text-ink-muted mt-0.5 size-4 shrink-0" aria-hidden />
          <span>
            This exact file was already imported
            {batch.duplicateOfBatchId !== null && <> as batch #{batch.duplicateOfBatchId}</>}.
            Nothing was re-applied; the re-send is recorded in the import history.
          </span>
        </p>
      )}
      {batch.status === 'Failed' && (
        <p
          className="mt-3 flex items-start gap-2 rounded-md bg-rose-50 px-3 py-2 text-sm text-rose-900"
          role="alert"
        >
          <Ban className="mt-0.5 size-4 shrink-0" aria-hidden />
          {batch.failureReason ?? 'The file could not be parsed.'}
        </p>
      )}

      {batch.status !== 'Duplicate' && (
        <div className="mt-4">
          <ImportStats batch={batch} />
        </div>
      )}
      {batch.rejectedRows > 0 && (
        <div className="mt-4">
          <h3 className="mb-2 text-sm font-medium">Rejected rows by error code</h3>
          <ErrorsByCode errorsByCode={batch.errorsByCode} />
        </div>
      )}
      {batch.status === 'Duplicate' && batch.duplicateOfBatchId !== null ? (
        <Link
          to={`/imports/${batch.duplicateOfBatchId}`}
          className="text-accent mt-4 inline-block text-sm font-medium hover:underline"
        >
          View the original import →
        </Link>
      ) : (
        <Link
          to={`/imports/${batch.id}`}
          className="text-accent mt-4 inline-block text-sm font-medium hover:underline"
        >
          {batch.rejectedRows > 0 ? 'Open error report →' : 'View batch details →'}
        </Link>
      )}
    </div>
  );
}

/** Golden sample files from the repo, bundled with the live demo (copied into dist/samples). */
const SAMPLE_FILES = [
  { lenderCode: 'ACB', fileName: 'ACB_portfolio_20261201.csv', label: 'ACB · CSV' },
  { lenderCode: 'HCFCU', fileName: 'HCFCU_loans_2026-12-01.json', label: 'HCFCU · JSON' },
  { lenderCode: 'GCS', fileName: 'GCS_PORTFOLIO_20261201.xml', label: 'GCS · XML' },
] as const;

export function UploadForm() {
  const ids = { lender: useId(), file: useId(), hint: useId() };
  const lenders = useLenders();
  const upload = useUploadImport();
  const fileInput = useRef<HTMLInputElement>(null);
  const [lenderCode, setLenderCode] = useState('');
  const [file, setFile] = useState<File | null>(null);
  const [validation, setValidation] = useState<string | null>(null);

  const lender = lenders.data?.find((l) => l.code === lenderCode);
  const extension = lender ? FORMAT_EXTENSION[lender.format] : undefined;

  const onSubmit = (event: SubmitEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (!lender || !extension) {
      setValidation('Choose the lender that sent the file.');
      return;
    }
    if (!file) {
      setValidation('Choose a file to upload.');
      return;
    }
    if (!file.name.toLowerCase().endsWith(extension)) {
      setValidation(
        `${lender.code} sends ${lender.format.toUpperCase()} files. Choose a ${extension} file.`,
      );
      return;
    }
    setValidation(null);
    upload.mutate(
      { lenderCode: lender.code, file },
      {
        onSuccess: () => {
          setFile(null);
          if (fileInput.current) fileInput.current.value = '';
        },
      },
    );
  };

  const problem = upload.error instanceof ApiError ? upload.error.problem : null;

  const uploadSample = async (sample: (typeof SAMPLE_FILES)[number]) => {
    setLenderCode(sample.lenderCode);
    setValidation(null);
    const response = await fetch(`${import.meta.env.BASE_URL}samples/${sample.fileName}`);
    const blob = await response.blob();
    upload.mutate({ lenderCode: sample.lenderCode, file: new File([blob], sample.fileName) });
  };

  return (
    <form onSubmit={onSubmit} noValidate data-testid="upload-form" aria-describedby={ids.hint}>
      <p id={ids.hint} className="text-ink-muted mb-4 text-sm">
        Files are validated row by row; bad rows are rejected with an error code, good rows import.
      </p>
      <div className="grid gap-4 sm:grid-cols-2">
        <div>
          <label htmlFor={ids.lender} className="mb-1 block text-sm font-medium">
            Lender
          </label>
          <select
            id={ids.lender}
            className={controlClass}
            value={lenderCode}
            disabled={lenders.isPending || lenders.isError}
            onChange={(e) => {
              setLenderCode(e.target.value);
              setValidation(null);
            }}
          >
            <option value="">{lenders.isPending ? 'Loading lenders…' : 'Select a lender'}</option>
            {lenders.data?.map((l) => (
              <option key={l.code} value={l.code}>
                {l.name} ({l.code}, {l.format.toUpperCase()})
              </option>
            ))}
          </select>
          {lenders.isError && (
            <p className="mt-1 text-xs text-rose-800" role="alert">
              Could not load lenders: {errorMessage(lenders.error)}
            </p>
          )}
        </div>
        <div>
          <label htmlFor={ids.file} className="mb-1 block text-sm font-medium">
            Portfolio file
          </label>
          <input
            ref={fileInput}
            id={ids.file}
            type="file"
            accept={extension ?? '.csv,.json,.xml'}
            className={`${controlClass} file:mr-3 file:rounded file:border-0 file:bg-slate-100 file:px-2.5 file:py-1 file:text-sm file:font-medium`}
            onChange={(e) => {
              setFile(e.target.files?.[0] ?? null);
              setValidation(null);
            }}
          />
          <p className="text-ink-muted mt-1 text-xs">
            {lender
              ? `${lender.name} sends ${lender.format.toUpperCase()} (${extension}) files.`
              : 'CSV, JSON or XML, up to 200 MB.'}
          </p>
        </div>
      </div>

      {validation && (
        <p className="mt-3 text-sm text-rose-800" role="alert">
          {validation}
        </p>
      )}

      <div className="mt-4 flex items-center gap-3">
        <button
          type="submit"
          disabled={upload.isPending}
          className="bg-navy-800 hover:bg-navy-700 inline-flex items-center gap-2 rounded-md px-4 py-2 text-sm font-medium text-white disabled:cursor-wait disabled:opacity-60"
        >
          <Upload className="size-4" aria-hidden />
          {upload.isPending ? 'Importing…' : 'Upload and import'}
        </button>
        {upload.isPending && (
          <span className="text-ink-muted text-sm" role="status">
            Validating and importing rows…
          </span>
        )}
      </div>

      {IS_DEMO && (
        <div
          className="mt-4 rounded-lg border border-dashed border-slate-300 px-4 py-3 text-sm"
          data-testid="sample-files"
        >
          <p className="text-ink-muted">
            No lender file handy? Import one of the repo&apos;s sample files. Each has deliberately
            broken rows, and the results shown are what the real .NET engine reports.
          </p>
          <div className="mt-2 flex flex-wrap gap-2">
            {SAMPLE_FILES.map((sample) => (
              <span
                key={sample.fileName}
                className="inline-flex items-center overflow-hidden rounded-md border border-slate-300"
              >
                <button
                  type="button"
                  disabled={upload.isPending}
                  className="px-3 py-1.5 font-medium hover:bg-slate-50 disabled:opacity-60"
                  onClick={() => {
                    void uploadSample(sample);
                  }}
                >
                  Import {sample.label}
                </button>
                <a
                  href={`${import.meta.env.BASE_URL}samples/${sample.fileName}`}
                  download
                  className="text-ink-muted border-l border-slate-300 px-2 py-1.5 hover:bg-slate-50"
                  aria-label={`Download ${sample.fileName}`}
                >
                  <Download className="size-4" aria-hidden />
                </a>
              </span>
            ))}
          </div>
        </div>
      )}

      {upload.isError && (
        <div
          className="mt-5 flex items-start gap-2 rounded-lg border border-rose-200 bg-rose-50 px-4 py-3 text-sm text-rose-900"
          role="alert"
          data-testid="upload-error"
        >
          <XCircle className="mt-0.5 size-4 shrink-0" aria-hidden />
          <div>
            <p className="font-medium">{problem?.title ?? 'Upload failed'}</p>
            <p>{errorMessage(upload.error)}</p>
          </div>
        </div>
      )}
      {upload.isSuccess && <UploadResult batch={upload.data} />}
    </form>
  );
}
