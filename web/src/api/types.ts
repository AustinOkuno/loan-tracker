// Types mirroring docs/API.md. Keep in sync with the contract; do not add fields the API does not send.

export const COVERAGE_STATUSES = [
  'Compliant',
  'ExpiringSoon',
  'Underinsured',
  'Lapsed',
  'Missing',
] as const;
export type CoverageStatus = (typeof COVERAGE_STATUSES)[number];

export const LPI_STAGES = ['None', 'FirstNotice', 'SecondNotice', 'ForcePlace'] as const;
export type LpiStage = (typeof LPI_STAGES)[number];

export type ImportStatus =
  'Pending' | 'Processing' | 'Completed' | 'CompletedWithErrors' | 'Failed' | 'Duplicate';
export type FileFormat = 'Csv' | 'Json' | 'Xml';
export type CoverageType = 'Hazard' | 'Flood' | 'Wind';

export interface Paged<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
}

export interface StatusCounts {
  compliant: number;
  expiringSoon: number;
  underinsured: number;
  lapsed: number;
  missing: number;
}

export interface ImportBatch {
  id: number;
  lenderCode: string;
  lenderName: string;
  fileName: string;
  format: FileFormat;
  status: ImportStatus;
  receivedAt: string;
  completedAt: string | null;
  totalRows: number;
  acceptedRows: number;
  rejectedRows: number;
  /** Accepted loans that did not exist yet. */
  insertedLoans: number;
  /** Accepted loans that existed and whose data or coverage outcome changed. */
  updatedLoans: number;
  /** Accepted loans identical to what was stored; left untouched. */
  unchangedLoans: number;
  durationMs: number;
  /** totalRows / (durationMs / 1000); 0 when durationMs is 0. */
  rowsPerSecond: number;
  /** rejectedRows / totalRows, 0..1. */
  errorRate: number;
  errorsByCode: Record<string, number>;
  failureReason: string | null;
  /** For a Duplicate batch: the batch that first imported the same bytes. */
  duplicateOfBatchId: number | null;
}

export interface LoanSummary {
  id: number;
  lenderCode: string;
  loanNumber: string;
  borrowerName: string;
  propertyCity: string;
  propertyState: string;
  principalBalance: number;
  floodZone: string | null;
  status: CoverageStatus;
  lpiStage: LpiStage;
  reason: string | null;
  coverageEndsOn: string | null;
  /** Relative to "today" on the server. */
  daysUntilExpiration: number | null;
  lapsedSince: string | null;
  daysLapsed: number | null;
}

export interface Policy {
  id: number;
  coverageType: CoverageType;
  carrier: string;
  policyNumber: string;
  coverageAmount: number;
  effectiveDate: string;
  expirationDate: string;
  cancellationDate: string | null;
  inForce: boolean;
}

export interface CoverageFinding {
  coverageType: CoverageType;
  status: CoverageStatus;
  reason: string;
  coverageEndDate: string | null;
  daysUntilExpiration: number | null;
  daysLapsed: number | null;
}

export interface LoanDetail extends LoanSummary {
  propertyStreet: string;
  propertyZip: string;
  loanType: string;
  originalBalance: number;
  originationDate: string;
  maturityDate: string;
  lenderName: string;
  updatedAt: string;
  lastImportBatchId: number | null;
  policies: Policy[];
  findings: CoverageFinding[];
}

export interface LenderStats {
  lenderCode: string;
  lenderName: string;
  totalLoans: number;
  needsAttention: number;
  byStatus: StatusCounts;
}

export interface DashboardSummary {
  /** Evaluation date (yyyy-MM-dd). */
  asOf: string;
  totalLoans: number;
  totalPrincipal: number;
  /** Principal of loans that are not Compliant. */
  principalAtRisk: number;
  byStatus: StatusCounts;
  byLpiStage: { firstNotice: number; secondNotice: number; forcePlace: number };
  /** In-force required coverage ending within N days. */
  expiring: { within30: number; within60: number; within90: number };
  byLender: LenderStats[];
  /** Newest 5. */
  recentImports: ImportBatch[];
}

export interface Lender {
  code: string;
  name: string;
  format: FileFormat;
  loanCount: number;
}

export interface ImportError {
  rowNumber: number;
  loanNumber: string | null;
  field: string | null;
  code: string;
  message: string;
  rawValue: string | null;
}

export const LOAN_SORTS = [
  'daysLapsed',
  'coverageEndsOn',
  'principalBalance',
  'loanNumber',
] as const;
export type LoanSortField = (typeof LOAN_SORTS)[number];
export type LoanSort = LoanSortField | `-${LoanSortField}`;

export interface LoanQuery {
  status?: CoverageStatus[];
  lpiStage?: LpiStage;
  lender?: string;
  search?: string;
  sort?: LoanSort;
  page?: number;
  pageSize?: number;
}

/** RFC 9457 problem details, as returned by the API on 4xx/5xx. */
export interface ProblemDetails {
  type?: string;
  title?: string;
  status?: number;
  detail?: string;
  instance?: string;
  errors?: Record<string, string[]>;
}
