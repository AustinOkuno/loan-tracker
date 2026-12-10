import type {
  CoverageStatus,
  FileFormat,
  ImportStatus,
  LpiStage,
  StatusCounts,
} from '../api/types';

/**
 * Coverage status colors. A fixed severity scale (calm → warning → serious → critical → most severe),
 * validated with the dataviz palette checker on white: every pair passes CVD separation (ΔE ≥ 11)
 * and the normal-vision floor (ΔE ≥ 15). Amber is below 3:1 against white, so status is always
 * shown with an icon and a text label, never color alone.
 */
export const STATUS_META: Record<
  CoverageStatus,
  { label: string; color: string; description: string; key: keyof StatusCounts; severity: number }
> = {
  Compliant: {
    label: 'Compliant',
    color: '#3d7fbf',
    description: 'All required coverage in force',
    key: 'compliant',
    severity: 0,
  },
  ExpiringSoon: {
    label: 'Expiring soon',
    color: '#efa80f',
    description: 'Coverage ends within 30 days, no renewal on file',
    key: 'expiringSoon',
    severity: 1,
  },
  Underinsured: {
    label: 'Underinsured',
    color: '#e2672b',
    description: 'Coverage below the principal balance',
    key: 'underinsured',
    severity: 2,
  },
  Lapsed: {
    label: 'Lapsed',
    color: '#b81f3a',
    description: 'Required coverage expired or cancelled',
    key: 'lapsed',
    severity: 3,
  },
  Missing: {
    label: 'Missing',
    color: '#7f3291',
    description: 'No required policy on file',
    key: 'missing',
    severity: 4,
  },
};

export const LPI_META: Record<LpiStage, { label: string; description: string }> = {
  None: { label: 'None', description: 'No lender-placed insurance action' },
  FirstNotice: { label: 'First notice', description: 'Lapsed 0–29 days: borrower notified' },
  SecondNotice: { label: 'Second notice', description: 'Lapsed 30–44 days: final warning sent' },
  ForcePlace: { label: 'Force place', description: 'Lapsed 45+ days or missing: place coverage' },
};

export const IMPORT_STATUS_META: Record<
  ImportStatus,
  { label: string; tone: 'neutral' | 'good' | 'warning' | 'critical' | 'info' }
> = {
  Pending: { label: 'Pending', tone: 'neutral' },
  Processing: { label: 'Processing', tone: 'info' },
  Completed: { label: 'Completed', tone: 'good' },
  CompletedWithErrors: { label: 'Completed with errors', tone: 'warning' },
  Failed: { label: 'Failed', tone: 'critical' },
  Duplicate: { label: 'Duplicate', tone: 'neutral' },
};

export function needsAttention(counts: StatusCounts): number {
  return counts.expiringSoon + counts.underinsured + counts.lapsed + counts.missing;
}

/** File extension each lender format must use (the API rejects mismatches with 400). */
export const FORMAT_EXTENSION: Record<FileFormat, string> = {
  Csv: '.csv',
  Json: '.json',
  Xml: '.xml',
};
