// Deterministic, fictional demo data for MSW. All people, lenders and carriers are invented;
// addresses use real Texas city names only. Coverage statuses are derived from generated policies
// with the same rules as LoanTracker.Domain's CoverageEvaluator, so the data is self-consistent.
import type {
  CoverageFinding,
  CoverageStatus,
  CoverageType,
  DashboardSummary,
  ImportBatch,
  ImportError,
  Lender,
  LoanDetail,
  LoanSummary,
  LpiStage,
  Policy,
  StatusCounts,
} from '../api/types';

/** Unit tests pin the date; the live demo uses today so dates and countdowns look current. */
const PINNED = import.meta.env.MODE === 'test';
export const AS_OF = PINNED ? '2026-12-07' : new Date().toISOString().slice(0, 10);
/** Tests use a small portfolio; the demo uses one large enough for the charts to look real. */
const SCALE = PINNED ? 1 : 40;

export const lenders: Lender[] = [
  { code: 'ACB', name: 'Alamo Community Bank', format: 'Csv', loanCount: 0 },
  { code: 'HCFCU', name: 'Hill Country Federal Credit Union', format: 'Json', loanCount: 0 },
  { code: 'GCS', name: 'Gulf Coast Savings', format: 'Xml', loanCount: 0 },
];

// --- deterministic randomness -------------------------------------------------------------------
function mulberry32(seed: number) {
  let a = seed;
  return () => {
    a |= 0;
    a = (a + 0x6d2b79f5) | 0;
    let t = Math.imul(a ^ (a >>> 15), 1 | a);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}
const rand = mulberry32(20261207);
const int = (min: number, max: number) => Math.floor(rand() * (max - min + 1)) + min;
const pick = <T>(items: readonly T[]): T => items[int(0, items.length - 1)]!;

// --- date helpers (UTC calendar days) ----------------------------------------------------------
const DAY = 86_400_000;
const toDay = (iso: string) => Date.parse(`${iso}T00:00:00Z`) / DAY;
const fromDay = (day: number) => new Date(day * DAY).toISOString().slice(0, 10);
const TODAY = toDay(AS_OF);

// --- reference data ----------------------------------------------------------------------------
const FIRST = [
  'Maria',
  'James',
  'Ana',
  'Daniel',
  'Sofia',
  'Marcus',
  'Elena',
  'Tyler',
  'Priya',
  'Caleb',
  'Lucia',
  'Robert',
  'Hannah',
  'Mateo',
  'Grace',
  'Wesley',
  'Nadia',
  'Owen',
  'Camila',
  'Dustin',
  'Leah',
  'Javier',
  'Brooke',
  'Andre',
  'Rosa',
  'Colton',
  'Mei',
  'Travis',
  'Imani',
  'Reid',
];
const LAST = [
  'Garza',
  'Nguyen',
  'Treviño',
  'Whitfield',
  'Okafor',
  'Delgado',
  'Hollis',
  'Ramirez',
  'Patel',
  'Brennan',
  'Castillo',
  'Lindqvist',
  'Moreno',
  'Haskins',
  'Villarreal',
  'Tran',
  'Prescott',
  'Salazar',
  'Kowalski',
  'Mendez',
  'Abernathy',
  'Cortez',
  'Yoder',
  'Fuentes',
  'Langston',
];
const STREETS = [
  'Commerce St',
  'River Rd',
  'Ocean Dr',
  'Pecan Ln',
  'Bluebonnet Way',
  'Live Oak Dr',
  'Mesquite Trl',
  'Guadalupe St',
  'Bayshore Blvd',
  'Cypress Creek Rd',
  'Mission Rd',
  'Seawall Blvd',
];

interface CityInfo {
  city: string;
  zip: string;
  floodZones: readonly string[];
}
const ACB_CITIES: CityInfo[] = [
  { city: 'San Antonio', zip: '782', floodZones: ['X', 'X', 'X', 'AE', 'X'] },
  { city: 'Seguin', zip: '781', floodZones: ['X', 'AE', 'X'] },
  { city: 'Boerne', zip: '780', floodZones: ['X', 'X', 'A'] },
];
const HCFCU_CITIES: CityInfo[] = [
  { city: 'New Braunfels', zip: '781', floodZones: ['X', 'AE', 'X'] },
  { city: 'Kerrville', zip: '780', floodZones: ['X', 'X', 'AE'] },
  { city: 'Fredericksburg', zip: '786', floodZones: ['X', 'X', 'C'] },
  { city: 'Austin', zip: '787', floodZones: ['X', 'X', 'X', 'AE'] },
];
const GCS_CITIES: CityInfo[] = [
  { city: 'Corpus Christi', zip: '784', floodZones: ['VE', 'AE', 'X'] },
  { city: 'Galveston', zip: '775', floodZones: ['VE', 'AE', 'AE'] },
  { city: 'League City', zip: '775', floodZones: ['AE', 'X'] },
  { city: 'Port Lavaca', zip: '779', floodZones: ['AE', 'VE', 'X'] },
];
const HAZARD_CARRIERS = [
  'Lone Star Mutual',
  'Hill Country Insurance',
  'Gulf States Indemnity',
  'Bluebonnet Casualty',
];
const FLOOD_CARRIERS = ['Brazos River Flood Co.', 'Coastal Plains Flood Underwriters'];
const LOAN_TYPES = ['Conventional', 'Conventional', 'Conventional', 'Fha', 'Va', 'Usda', 'Jumbo'];

// --- coverage evaluation (mirrors src/LoanTracker.Domain/Coverage/CoverageEvaluator.cs) --------
const SEVERITY: CoverageStatus[] = [
  'Compliant',
  'ExpiringSoon',
  'Underinsured',
  'Lapsed',
  'Missing',
];
const requiresFlood = (zone: string | null) => !!zone && /^[AV]/i.test(zone.trim());
const endDay = (p: Policy) =>
  Math.min(toDay(p.expirationDate), p.cancellationDate ? toDay(p.cancellationDate) : Infinity);

function evaluate(type: CoverageType, policies: Policy[], principal: number): CoverageFinding {
  const own = policies.filter((p) => p.coverageType === type);
  if (own.length === 0)
    return {
      coverageType: type,
      status: 'Missing',
      reason: `No ${type} policy on file`,
      coverageEndDate: null,
      daysUntilExpiration: null,
      daysLapsed: null,
    };

  const inForce = own
    .filter((p) => toDay(p.effectiveDate) <= TODAY && TODAY < endDay(p))
    .sort((a, b) => endDay(b) - endDay(a))[0];

  if (!inForce) {
    const last = own.filter((p) => endDay(p) <= TODAY).sort((a, b) => endDay(b) - endDay(a))[0];
    if (!last) {
      const future = own[0]!;
      return {
        coverageType: type,
        status: 'Missing',
        reason: `${type} policy ${future.policyNumber} is not effective until ${future.effectiveDate}`,
        coverageEndDate: null,
        daysUntilExpiration: null,
        daysLapsed: null,
      };
    }
    const daysLapsed = TODAY - endDay(last);
    const why =
      last.cancellationDate && last.cancellationDate < last.expirationDate
        ? `cancelled ${last.cancellationDate}`
        : `expired ${last.expirationDate}`;
    return {
      coverageType: type,
      status: 'Lapsed',
      reason: `${type} policy ${last.policyNumber} ${why} (${daysLapsed} days lapsed)`,
      coverageEndDate: fromDay(endDay(last)),
      daysUntilExpiration: null,
      daysLapsed,
    };
  }

  const daysLeft = endDay(inForce) - TODAY;
  const end = fromDay(endDay(inForce));
  const renewed = own.some(
    (p) =>
      p !== inForce && toDay(p.effectiveDate) <= endDay(inForce) && endDay(p) > endDay(inForce),
  );
  const usd = (n: number) => `$${Math.round(n).toLocaleString('en-US')}`;
  if (inForce.coverageAmount < principal)
    return {
      coverageType: type,
      status: 'Underinsured',
      reason: `${type} coverage ${usd(inForce.coverageAmount)} is below required ${usd(principal)}`,
      coverageEndDate: end,
      daysUntilExpiration: daysLeft,
      daysLapsed: null,
    };
  if (!renewed && daysLeft <= 30)
    return {
      coverageType: type,
      status: 'ExpiringSoon',
      reason: `${type} policy ${inForce.policyNumber} ends in ${daysLeft} days with no renewal on file`,
      coverageEndDate: end,
      daysUntilExpiration: daysLeft,
      daysLapsed: null,
    };
  return {
    coverageType: type,
    status: 'Compliant',
    reason: `${type} policy ${inForce.policyNumber} in force`,
    coverageEndDate: end,
    daysUntilExpiration: daysLeft,
    daysLapsed: null,
  };
}

function stageFor(status: CoverageStatus, maxDaysLapsed: number): LpiStage {
  if (status !== 'Lapsed' && status !== 'Missing') return 'None';
  if (status === 'Missing' && maxDaysLapsed < 0) return 'ForcePlace';
  if (maxDaysLapsed >= 45) return 'ForcePlace';
  return maxDaysLapsed >= 30 ? 'SecondNotice' : 'FirstNotice';
}

// --- generation ----------------------------------------------------------------------------------
type Scenario = 'ok' | 'renewed' | 'expiring' | 'under' | 'lapsed' | 'cancelled' | 'missing';
// Tests get plenty of every status in a small portfolio; the demo mirrors the generator's realistic
// mix (about 1 loan in 5 needing attention, as in docs/BENCHMARKS.md runs).
const SCENARIOS: [Scenario, number][] = PINNED
  ? [
      ['ok', 62],
      ['renewed', 4],
      ['expiring', 9],
      ['under', 5],
      ['lapsed', 12],
      ['cancelled', 3],
      ['missing', 5],
    ]
  : [
      ['ok', 70],
      ['renewed', 9],
      ['expiring', 6],
      ['under', 3],
      ['lapsed', 7],
      ['cancelled', 2],
      ['missing', 3],
    ];
function pickScenario(): Scenario {
  let roll = int(1, 100);
  for (const [s, weight] of SCENARIOS) {
    if ((roll -= weight) <= 0) return s;
  }
  return 'ok';
}

let policyId = 1;
function makePolicy(type: CoverageType, scenario: Scenario, principal: number): Policy[] {
  const carrier = type === 'Flood' ? pick(FLOOD_CARRIERS) : pick(HAZARD_CARRIERS);
  const prefix = type === 'Flood' ? 'FL' : type === 'Wind' ? 'WN' : 'HO';
  const number = () => `${prefix}-${int(1_000_000, 9_999_999)}`;
  const amount = Math.ceil((principal * (1.05 + rand() * 0.3)) / 1000) * 1000;
  const policy = (eff: number, exp: number, extra: Partial<Policy> = {}): Policy => ({
    id: policyId++,
    coverageType: type,
    carrier,
    policyNumber: number(),
    coverageAmount: amount,
    effectiveDate: fromDay(eff),
    expirationDate: fromDay(exp),
    cancellationDate: null,
    inForce: false,
    ...extra,
  });

  switch (scenario) {
    case 'missing':
      return [];
    case 'expiring': {
      const eff = TODAY - (365 - int(1, 30));
      return [policy(eff, eff + 365)];
    }
    case 'renewed': {
      const eff = TODAY - (365 - int(3, 25));
      return [policy(eff, eff + 365), policy(eff + 365, eff + 730)];
    }
    case 'under': {
      const eff = TODAY - int(20, 300);
      return [
        policy(eff, eff + 365, {
          coverageAmount: Math.floor((principal * (0.6 + rand() * 0.3)) / 1000) * 1000,
        }),
      ];
    }
    case 'lapsed': {
      const end = TODAY - int(0, 75);
      return [policy(end - 365, end)];
    }
    case 'cancelled': {
      const eff = TODAY - int(120, 300);
      return [policy(eff, eff + 365, { cancellationDate: fromDay(TODAY - int(5, 60)) })];
    }
    default: {
      const eff = TODAY - int(10, 320);
      return [policy(eff, eff + 365)];
    }
  }
}

/** The batch that last touched a lender's loans: the newest file per lender (see demoBatches). */
function lastImport(code: string): { updatedAt: string; lastImportBatchId: number } {
  if (PINNED) {
    return {
      updatedAt: '2026-12-07T06:02:14Z',
      lastImportBatchId: code === 'ACB' ? 11 : code === 'HCFCU' ? 10 : 9,
    };
  }
  const index = lenders.findIndex((l) => l.code === code);
  return {
    updatedAt: `${fromDay(TODAY - index)}T06:0${index}:14Z`,
    lastImportBatchId: 10 + index,
  };
}

function makeLoans(): LoanDetail[] {
  const plan: [Lender, number, CityInfo[], (i: number) => string][] = [
    [lenders[0]!, 64 * SCALE, ACB_CITIES, (i) => `ACB-${String(i).padStart(7, '0')}`],
    [
      lenders[1]!,
      52 * SCALE,
      HCFCU_CITIES,
      (i) => `HC-${2016 + (i % 9)}-${String(100 + i * 7).padStart(6, '0')}`,
    ],
    [lenders[2]!, 44 * SCALE, GCS_CITIES, (i) => `GCS-${1_000_000 + i}`],
  ];
  const loans: LoanDetail[] = [];
  let id = 1;
  for (const [lender, count, cities, loanNumber] of plan) {
    for (let i = 1; i <= count; i++) {
      const city = pick(cities);
      const floodZone = rand() < 0.08 ? null : pick(city.floodZones);
      const loanType = pick(LOAN_TYPES);
      const original =
        Math.round((120_000 + rand() * (loanType === 'Jumbo' ? 900_000 : 380_000)) / 500) * 500;
      const principal = Math.round(original * (0.55 + rand() * 0.42) * 100) / 100;
      const originationDay = TODAY - int(400, 3600);

      // Hazard gets the loan's scenario; flood (when required) is usually fine but sometimes the problem.
      const scenario = pickScenario();
      const policies = makePolicy('Hazard', scenario, principal);
      if (requiresFlood(floodZone)) {
        const floodScenario: Scenario =
          rand() < 0.75 ? 'ok' : pick(['lapsed', 'missing', 'expiring', 'under'] as const);
        policies.push(...makePolicy('Flood', floodScenario, principal));
      }
      if (lender.code === 'GCS' && rand() < 0.5)
        policies.push(...makePolicy('Wind', 'ok', principal));
      for (const p of policies) p.inForce = toDay(p.effectiveDate) <= TODAY && TODAY < endDay(p);

      const required: CoverageType[] = requiresFlood(floodZone) ? ['Hazard', 'Flood'] : ['Hazard'];
      const findings = required.map((t) => evaluate(t, policies, principal));
      const worst = findings.reduce((a, b) =>
        SEVERITY.indexOf(b.status) > SEVERITY.indexOf(a.status) ? b : a,
      );
      const maxLapsed = Math.max(...findings.map((f) => f.daysLapsed ?? -1));
      const expiring = findings.filter((f) => f.daysUntilExpiration !== null);
      const soonest = expiring.sort((a, b) => a.daysUntilExpiration! - b.daysUntilExpiration!)[0];

      const first = pick(FIRST);
      const last = pick(LAST);
      loans.push({
        id: id++,
        lenderCode: lender.code,
        lenderName: lender.name,
        loanNumber: loanNumber(i),
        borrowerName: `${first} ${last}`,
        propertyStreet: `${int(100, 9900)} ${pick(STREETS)}`,
        propertyCity: city.city,
        propertyState: 'TX',
        propertyZip: `${city.zip}${String(int(1, 99)).padStart(2, '0')}`,
        loanType,
        originalBalance: original,
        principalBalance: principal,
        originationDate: fromDay(originationDay),
        maturityDate: fromDay(originationDay + 365 * 30),
        floodZone,
        status: worst.status,
        lpiStage: stageFor(worst.status, maxLapsed),
        reason: worst.reason,
        coverageEndsOn: soonest?.coverageEndDate ?? null,
        daysUntilExpiration: soonest?.daysUntilExpiration ?? null,
        lapsedSince: maxLapsed >= 0 ? fromDay(TODAY - maxLapsed) : null,
        daysLapsed: maxLapsed >= 0 ? maxLapsed : null,
        ...lastImport(lender.code),
        policies,
        findings,
      });
    }
  }
  return loans;
}

export const loans: LoanDetail[] = makeLoans();
for (const lender of lenders)
  lender.loanCount = loans.filter((l) => l.lenderCode === lender.code).length;

export function toSummary(loan: LoanDetail): LoanSummary {
  return {
    id: loan.id,
    lenderCode: loan.lenderCode,
    loanNumber: loan.loanNumber,
    borrowerName: loan.borrowerName,
    propertyCity: loan.propertyCity,
    propertyState: loan.propertyState,
    principalBalance: loan.principalBalance,
    floodZone: loan.floodZone,
    status: loan.status,
    lpiStage: loan.lpiStage,
    reason: loan.reason,
    coverageEndsOn: loan.coverageEndsOn,
    daysUntilExpiration: loan.daysUntilExpiration,
    lapsedSince: loan.lapsedSince,
    daysLapsed: loan.daysLapsed,
  };
}

// --- imports ---------------------------------------------------------------------------------------
const ERROR_TEMPLATES: Record<
  string,
  { field: string; message: string; raw: () => string | null }
> = {
  REQUIRED: { field: 'BorrowerName', message: 'BorrowerName is required', raw: () => null },
  INVALID_DATE: {
    field: 'Policies[0].ExpirationDate',
    message: "'13/45/2026' is not a valid date (MM/dd/yyyy)",
    raw: () => '13/45/2026',
  },
  INVALID_AMOUNT: {
    field: 'PrincipalBalance',
    message: "'1O2,500.00' is not a valid amount",
    raw: () => '1O2,500.00',
  },
  INVALID_ZIP: {
    field: 'PropertyZip',
    message: "'7820' is not a 5-digit ZIP or ZIP+4",
    raw: () => '7820',
  },
  INVALID_STATE: {
    field: 'PropertyState',
    message: "'Tx.' is not a USPS state code",
    raw: () => 'Tx.',
  },
  DATE_ORDER: {
    field: 'MaturityDate',
    message: 'MaturityDate must be after OriginationDate',
    raw: () => '01/01/2010',
  },
  UNKNOWN_CODE: {
    field: 'LoanType',
    message: "'CONVENTNL' is not a known loan type",
    raw: () => 'CONVENTNL',
  },
  DUPLICATE_LOAN: {
    field: 'LoanNumber',
    message: 'Loan number already appeared earlier in this file',
    raw: () => null,
  },
  POLICY_INCOMPLETE: {
    field: 'Policies[1]',
    message: 'Flood policy is missing PolicyNumber, CoverageAmount',
    raw: () => null,
  },
  BALANCE_EXCEEDS_ORIGINAL: {
    field: 'PrincipalBalance',
    message: 'Principal balance exceeds original balance',
    raw: () => '412000.00',
  },
};

function batch(
  id: number,
  lenderIndex: number,
  fileName: string,
  receivedAt: string,
  totalRows: number,
  durationMs: number,
  errorsByCode: Record<string, number>,
  extra: Partial<ImportBatch> = {},
): ImportBatch {
  const lender = lenders[lenderIndex]!;
  const rejectedRows = Object.values(errorsByCode).reduce((a, b) => a + b, 0);
  const acceptedRows = totalRows - rejectedRows;
  return {
    id,
    lenderCode: lender.code,
    lenderName: lender.name,
    fileName,
    format: lender.format,
    status: rejectedRows > 0 ? 'CompletedWithErrors' : 'Completed',
    receivedAt,
    completedAt: new Date(Date.parse(receivedAt) + durationMs).toISOString(),
    totalRows,
    acceptedRows,
    rejectedRows,
    insertedLoans: Math.round(acceptedRows * 0.04),
    updatedLoans: Math.round(acceptedRows * 0.15),
    unchangedLoans:
      acceptedRows - Math.round(acceptedRows * 0.04) - Math.round(acceptedRows * 0.15),
    durationMs,
    rowsPerSecond: durationMs > 0 ? Math.round(totalRows / (durationMs / 1000)) : 0,
    errorRate: totalRows > 0 ? rejectedRows / totalRows : 0,
    errorsByCode,
    failureReason: null,
    duplicateOfBatchId: null,
    ...extra,
  };
}

const PINNED_BATCHES: ImportBatch[] = [
  batch(11, 0, 'ACB_portfolio_20261207.csv', '2026-12-07T06:00:03Z', 50_000, 1_840, {
    INVALID_DATE: 61,
    INVALID_ZIP: 38,
    REQUIRED: 22,
    DUPLICATE_LOAN: 9,
    INVALID_AMOUNT: 14,
  }),
  batch(10, 1, 'HCFCU_loans_2026-12-06.json', '2026-12-06T06:00:11Z', 32_400, 1_520, {
    POLICY_INCOMPLETE: 17,
    DATE_ORDER: 6,
  }),
  batch(9, 2, 'GCS_PORTFOLIO_20261205.xml', '2026-12-05T06:01:40Z', 27_150, 2_310, {}),
  batch(8, 0, 'ACB_portfolio_20261130.csv', '2026-11-30T06:00:02Z', 49_820, 1_790, {
    INVALID_DATE: 48,
    INVALID_ZIP: 41,
    REQUIRED: 19,
  }),
  batch(7, 1, 'HCFCU_loans_2026-11-29.json', '2026-11-29T06:00:09Z', 32_310, 1_480, {
    UNKNOWN_CODE: 12,
    BALANCE_EXCEEDS_ORIGINAL: 4,
  }),
  batch(
    6,
    2,
    'GCS_PORTFOLIO_20261128.xml',
    '2026-11-28T06:02:05Z',
    0,
    40,
    {},
    {
      status: 'Failed',
      failureReason: 'XML is not well-formed: unexpected end of file at line 18342, position 7',
    },
  ),
  batch(5, 0, 'ACB_portfolio_20261123.csv', '2026-11-23T06:00:04Z', 49_610, 1_910, {
    INVALID_DATE: 55,
    REQUIRED: 30,
    INVALID_ZIP: 29,
  }),
  batch(4, 1, 'HCFCU_loans_2026-11-22.json', '2026-11-22T06:00:15Z', 32_190, 1_430, {}),
  batch(3, 2, 'GCS_PORTFOLIO_20261121.xml', '2026-11-21T06:01:12Z', 27_020, 2_260, {
    INVALID_STATE: 3,
  }),
  batch(2, 0, 'ACB_portfolio_20261116.csv', '2026-11-16T06:00:01Z', 49_400, 2_050, {
    INVALID_DATE: 70,
    INVALID_ZIP: 33,
    REQUIRED: 25,
    DUPLICATE_LOAN: 12,
  }),
  batch(1, 2, 'GCS_PORTFOLIO_20261114.xml', '2026-11-14T06:00:58Z', 26_900, 2_400, {
    DATE_ORDER: 2,
  }),
];

/** Weekly snapshots per lender, newest on AS_OF, with row counts that match the demo portfolio. */
function demoBatches(): ImportBatch[] {
  const files: [number, (d: string) => string, number, number][] = [
    // [lender index, file name, days before AS_OF, hour offset in seconds]
    [0, (d) => `ACB_portfolio_${d.replaceAll('-', '')}.csv`, 0, 3],
    [1, (d) => `HCFCU_loans_${d}.json`, 1, 11],
    [2, (d) => `GCS_PORTFOLIO_${d.replaceAll('-', '')}.xml`, 2, 100],
  ];
  const errorMixes: Record<string, number>[] = [
    { INVALID_DATE: 31, INVALID_ZIP: 19, REQUIRED: 12, DUPLICATE_LOAN: 5, INVALID_AMOUNT: 8 },
    { POLICY_INCOMPLETE: 14, DATE_ORDER: 6, UNKNOWN_CODE: 9, BALANCE_EXCEEDS_ORIGINAL: 3 },
    { INVALID_STATE: 4, FUTURE_DATE: 3, TOO_LONG: 2, NON_POSITIVE_AMOUNT: 5 },
    {},
  ];
  const result: ImportBatch[] = [];
  let id = 1;
  for (let week = 3; week >= 0; week--) {
    for (const [lenderIndex, name, daysBack, seconds] of files) {
      const lender = lenders[lenderIndex]!;
      const day = fromDay(TODAY - daysBack - week * 7);
      const errors = errorMixes[(lenderIndex + week) % errorMixes.length]!;
      const rejected = Object.values(errors).reduce((a, b) => a + b, 0);
      // The portfolio grows a little each week; the newest file matches the loans on screen.
      const rows = Math.round(lender.loanCount * (1 - week * 0.004)) + rejected;
      const failed = week === 2 && lenderIndex === 2;
      result.push(
        batch(
          id++,
          lenderIndex,
          name(day),
          `${day}T06:0${lenderIndex}:${String(seconds % 60).padStart(2, '0')}Z`,
          failed ? 0 : rows,
          failed ? 40 : Math.round(rows / (lender.format === 'Csv' ? 24 : 21)),
          failed ? {} : errors,
          failed
            ? {
                status: 'Failed',
                failureReason:
                  'XML is not well-formed: unexpected end of file at line 18342, position 7',
              }
            : {},
        ),
      );
    }
  }
  return result;
}

export const importBatches: ImportBatch[] = PINNED ? PINNED_BATCHES : demoBatches();

function makeErrors(b: ImportBatch): ImportError[] {
  const errors: ImportError[] = [];
  const codes = Object.entries(b.errorsByCode).flatMap(([code, n]) => Array<string>(n).fill(code));
  // Spread rows across the file deterministically, then order by row number like the API.
  const local = mulberry32(b.id * 7919);
  const rows = new Set<number>();
  while (rows.size < codes.length) rows.add(Math.floor(local() * b.totalRows) + 1);
  const sortedRows = [...rows].sort((x, y) => x - y);
  codes.sort(() => local() - 0.5);
  sortedRows.forEach((rowNumber, i) => {
    const code = codes[i]!;
    const t = ERROR_TEMPLATES[code] ?? { field: null, message: code, raw: () => null };
    errors.push({
      rowNumber,
      loanNumber:
        code === 'REQUIRED' && i % 3 === 0
          ? null
          : `${b.lenderCode}-${String(rowNumber).padStart(7, '0')}`,
      field: t.field,
      code,
      message: t.message,
      rawValue: t.raw(),
    });
  });
  return errors;
}

export const importErrors = new Map<number, ImportError[]>(
  importBatches.map((b) => [b.id, makeErrors(b)]),
);

// --- dashboard summary ------------------------------------------------------------------------------
function countStatuses(items: LoanSummary[]): StatusCounts {
  const counts: StatusCounts = {
    compliant: 0,
    expiringSoon: 0,
    underinsured: 0,
    lapsed: 0,
    missing: 0,
  };
  for (const l of items) {
    const key = (l.status.charAt(0).toLowerCase() + l.status.slice(1)) as keyof StatusCounts;
    counts[key]++;
  }
  return counts;
}

export function buildSummary(): DashboardSummary {
  const within = (n: number) =>
    loans.filter((l) => l.daysUntilExpiration !== null && l.daysUntilExpiration <= n).length;
  const atRisk = loans.filter((l) => l.status !== 'Compliant');
  return {
    asOf: AS_OF,
    totalLoans: loans.length,
    totalPrincipal: loans.reduce((s, l) => s + l.principalBalance, 0),
    principalAtRisk: atRisk.reduce((s, l) => s + l.principalBalance, 0),
    byStatus: countStatuses(loans),
    byLpiStage: {
      firstNotice: loans.filter((l) => l.lpiStage === 'FirstNotice').length,
      secondNotice: loans.filter((l) => l.lpiStage === 'SecondNotice').length,
      forcePlace: loans.filter((l) => l.lpiStage === 'ForcePlace').length,
    },
    expiring: { within30: within(30), within60: within(60), within90: within(90) },
    byLender: lenders.map((lender) => {
      const own = loans.filter((l) => l.lenderCode === lender.code);
      return {
        lenderCode: lender.code,
        lenderName: lender.name,
        totalLoans: own.length,
        needsAttention: own.filter((l) => l.status !== 'Compliant').length,
        byStatus: countStatuses(own),
      };
    }),
    recentImports: [...importBatches]
      .sort((a, b) => b.receivedAt.localeCompare(a.receivedAt))
      .slice(0, 5),
  };
}
