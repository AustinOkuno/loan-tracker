# Lender file formats and mapping profiles

Three fictional lenders send us portfolio snapshots. Each uses a different format and vocabulary,
which is the point: the ingestion engine maps all of them onto one canonical model through
**lender profiles** (`config/lenders/<CODE>.json`), so onboarding a new bank is a config file plus
tests, not new parsing code.

All lenders and people in this repo are fictional. Generated data uses Texas addresses.

## Semantics shared by every lender

- A file is a **snapshot**: every loan in it carries its complete current set of policies. On import,
  a loan is upserted by `(lender, loanNumber)` and its policies are **replaced** by the file's set.
  Loans not in the file are left untouched (files can be partial).
- A record with **any** error is rejected as a whole; other records in the file still import.
- Row numbers are 1-based data records (CSV header excluded; JSON array index + 1; Nth `Loan` element).
- A file sent twice byte-for-byte (same SHA-256) is reported as a `Duplicate` batch and not re-applied.
- Policy `ExpirationDate` is exclusive: coverage ends at the start of that day.

## Canonical model

| Field | Type | Required | Rules |
|---|---|---|---|
| LoanNumber | string ≤ 30 | yes | unique per lender per file (`DUPLICATE_LOAN`) |
| BorrowerName | string ≤ 200 | yes | several source fields are joined with a space |
| PropertyStreet | string ≤ 200 | yes | |
| PropertyCity | string ≤ 100 | yes | |
| PropertyState | 2 letters | yes | USPS state/territory code, case-insensitive, stored upper (`INVALID_STATE`) |
| PropertyZip | string | yes | `12345` or `12345-6789` (`INVALID_ZIP`) |
| LoanType | enum | yes | Conventional, Fha, Va, Usda, Heloc, Jumbo via ValueMaps (`UNKNOWN_CODE`) |
| OriginalBalance | decimal | yes | > 0 |
| PrincipalBalance | decimal | yes | ≥ 0; ≤ OriginalBalance unless Heloc (`BALANCE_EXCEEDS_ORIGINAL`) |
| OriginationDate | date | yes | ≤ file date (`FUTURE_DATE`) |
| MaturityDate | date | yes | > OriginationDate (`DATE_ORDER`) |
| FloodZone | string ≤ 4 | no | FEMA zone: A, AE, AH, AO, AR, A99, V, VE, X, B, C, D (`UNKNOWN_CODE`); blank = unknown |

Policy (0..n per loan):

| Field | Type | Required | Rules |
|---|---|---|---|
| CoverageType | enum | yes | Hazard, Flood, Wind via ValueMaps |
| Carrier | string ≤ 100 | yes | |
| PolicyNumber | string ≤ 50 | yes | |
| CoverageAmount | decimal | yes | > 0 |
| EffectiveDate | date | yes | |
| ExpirationDate | date | yes | > EffectiveDate (`DATE_ORDER`) |
| CancellationDate | date | no | ≥ EffectiveDate |

A policy group/node where **every** field is blank means "no policy" and is skipped. A group with
some but not all required fields is `POLICY_INCOMPLETE`.

Money amounts may contain `$`, thousands separators and surrounding spaces (`"$1,234.50"`). Parse
with invariant culture after stripping those. Anything else is `INVALID_AMOUNT`.

## Error codes

`REQUIRED`, `INVALID_DATE`, `INVALID_AMOUNT`, `NON_POSITIVE_AMOUNT`, `INVALID_STATE`, `INVALID_ZIP`,
`UNKNOWN_CODE`, `DATE_ORDER`, `BALANCE_EXCEEDS_ORIGINAL`, `DUPLICATE_LOAN`, `POLICY_INCOMPLETE`,
`FUTURE_DATE`, `MALFORMED_RECORD`, `TOO_LONG`. Source of truth: `src/LoanTracker.Ingestion/Abstractions/ErrorCodes.cs`.

A field error's `Field` is the canonical name (`PropertyZip`) or `Policies[i].<Field>` for policies.

### Validation details (as implemented)

- Every error in a record is reported (validation never stops at the first). Text values are trimmed;
  a value that is blank after trimming counts as missing.
- `MALFORMED_RECORD` is record-level (`Field` is null) and is the only error reported for that record:
  wrong CSV column count or a stray quote, a JSON record/policy that is not an object or a path that
  hits an object/array where a value is expected, an XML element with child elements where a value
  is expected. The loan number is still echoed when it can be read.
- `DUPLICATE_LOAN` compares trimmed loan numbers ordinally (case-sensitive). The first occurrence is
  judged on its own merits, even if it is itself invalid; every later one is rejected.
- `TOO_LONG` applies to every length-limited text field (limits in `FieldLimits`); an over-long
  flood zone is `TOO_LONG`, a short unknown one `UNKNOWN_CODE`. `RawValue` is cut to 200 characters.
- Coded values (`LoanType`, `CoverageType`) use the profile's value map, case-insensitively. Without a
  map, the canonical enum names themselves are accepted. FEMA flood zones always apply; a
  `FloodZone` value map only adds aliases.
- Policy indexes count every policy group/node in source order, including skipped all-blank ones,
  so `Policies[1]` is always ACB's flood group and the second element of HCFCU's `insurance`.
  A JSON `null` entry in `insurance` is an all-blank policy.
- The whole file is rejected (`FileRejectedException`) when it is empty, not parseable as its format,
  the CSV header lacks a column the profile maps, or the JSON has no records array at the profile's
  `recordsPath`. Structural breakage discovered later (truncated JSON/XML) is also a file rejection,
  possibly after earlier records were yielded: importers must treat the batch as failed.
- XML DTDs are prohibited (no entity expansion / XXE).

---

## ACB: Alamo Community Bank (CSV)

- Comma-delimited, UTF-8, header row, RFC 4180 quoting. Dates `MM/dd/yyyy` (also accept `M/d/yyyy`).
- One row per loan; hazard and flood policies are flattened into column groups `HAZ_*` and `FLD_*`.
- File name: `ACB_portfolio_YYYYMMDD.csv`.

```
LOAN_NO,BORROWER_NAME,PROP_ADDR,PROP_CITY,PROP_ST,PROP_ZIP,LOAN_TYPE,ORIG_AMT,CUR_PRIN_BAL,ORIG_DT,MAT_DT,FLOOD_ZONE,HAZ_CARRIER,HAZ_POLICY_NO,HAZ_COV_AMT,HAZ_EFF_DT,HAZ_EXP_DT,HAZ_CXL_DT,FLD_CARRIER,FLD_POLICY_NO,FLD_COV_AMT,FLD_EFF_DT,FLD_EXP_DT,FLD_CXL_DT
ACB-0000001,Maria Garza,1420 W Commerce St,San Antonio,TX,78207,CONV,"$245,000.00","$198,431.22",03/15/2019,04/01/2049,X,Lone Star Mutual,HO-55120931,"$260,000.00",03/01/2026,03/01/2027,,,,,,,
```

`LOAN_TYPE` codes: `CONV`, `FHA`, `VA`, `USDA`, `HELOC`, `JUMBO`.

## HCFCU: Hill Country Federal Credit Union (JSON)

- UTF-8 JSON object; loans under `loans`; policies under each loan's `insurance` array. ISO dates
  `yyyy-MM-dd`. Amounts are JSON numbers (but a bad file may send strings).
- Borrower name is split into `borrower.firstName` + `borrower.lastName`.
- File name: `HCFCU_loans_YYYY-MM-DD.json`.

```json
{
  "institution": "HCFCU",
  "generatedAt": "2026-12-01T06:00:00Z",
  "loans": [
    {
      "loanId": "HC-2019-000123",
      "borrower": { "firstName": "James", "lastName": "Nguyen" },
      "collateral": {
        "address": { "line1": "88 River Rd", "city": "New Braunfels", "state": "TX", "postalCode": "78130" },
        "floodZone": "AE"
      },
      "product": "Conventional",
      "originalAmount": 310000.00,
      "unpaidPrincipal": 287512.40,
      "originatedOn": "2019-05-14",
      "maturesOn": "2049-06-01",
      "insurance": [
        { "type": "HOMEOWNERS", "carrier": "Hill Country Insurance", "policyNumber": "HCI-88123",
          "dwellingCoverage": 320000.00, "termStart": "2026-05-14", "termEnd": "2027-05-14", "cancelledOn": null },
        { "type": "FLOOD", "carrier": "NFIP Direct", "policyNumber": "FL-1199203",
          "dwellingCoverage": 250000.00, "termStart": "2025-11-01", "termEnd": "2026-11-01", "cancelledOn": null }
      ]
    }
  ]
}
```

`product` values: `Conventional`, `FHA`, `VA`, `USDA`, `HELOC`, `Jumbo`. `type` values: `HOMEOWNERS`,
`DWELLING_FIRE` (both Hazard), `FLOOD`, `WINDSTORM`.

## GCS: Gulf Coast Savings (XML)

- UTF-8 XML with a default namespace `urn:gulfcoastsavings:portfolio:v2` (match on local names).
- Dates `yyyyMMdd`. Loan number and type are attributes; policies are `Coverages/Coverage` elements
  with attributes. Empty `cancelled=""` means not cancelled.
- File name: `GCS_PORTFOLIO_YYYYMMDD.xml`.

```xml
<?xml version="1.0" encoding="utf-8"?>
<LoanPortfolio xmlns="urn:gulfcoastsavings:portfolio:v2" asOf="20261201">
  <Loan number="GCS-1000001" type="F">
    <Borrower>Ana Treviño</Borrower>
    <Property>
      <Street>402 Ocean Dr</Street><City>Corpus Christi</City><State>TX</State><Zip>78401-2210</Zip>
      <FloodZone>VE</FloodZone>
    </Property>
    <Balances original="185000.00" current="161220.75"/>
    <Dates originated="20180702" matures="20480801"/>
    <Coverages>
      <Coverage kind="HZ" carrier="Gulf States Indemnity" policy="GSI-001922" amount="190000.00" effective="20260702" expires="20270702" cancelled=""/>
      <Coverage kind="FL" carrier="NFIP Direct" policy="FL-7781200" amount="185000.00" effective="20260115" expires="20270115" cancelled=""/>
      <Coverage kind="WN" carrier="TWIA" policy="TW-551029" amount="185000.00" effective="20260301" expires="20270301" cancelled=""/>
    </Coverages>
  </Loan>
</LoanPortfolio>
```

`type` codes: `C` Conventional, `F` FHA, `V` VA, `U` USDA, `H` HELOC, `J` Jumbo. `kind` codes: `HZ`
Hazard, `FL` Flood, `WN` Wind.

---

## Profile schema (`config/lenders/<CODE>.json`)

Mirrors `LenderProfile` in `src/LoanTracker.Ingestion/Profiles/LenderProfile.cs`. Field sources are
a string or an array of strings (joined with one space).

```json
{
  "code": "ACB",
  "name": "Alamo Community Bank",
  "format": "Csv",
  "dateFormats": ["MM/dd/yyyy", "M/d/yyyy"],
  "csv": { "delimiter": "," },
  "fields": { "LoanNumber": "LOAN_NO", "BorrowerName": "BORROWER_NAME", "...": "..." },
  "policyGroups": [
    { "coverageType": "Hazard", "fields": { "Carrier": "HAZ_CARRIER", "...": "..." } },
    { "coverageType": "Flood",  "fields": { "Carrier": "FLD_CARRIER", "...": "..." } }
  ],
  "valueMaps": { "LoanType": { "CONV": "Conventional", "FHA": "Fha" } }
}
```

JSON lenders use `"json": { "recordsPath": "loans", "policiesPath": "insurance" }` and `policyFields`;
XML lenders use `"xml": { "recordElement": "Loan", "policyPath": "Coverages.Coverage" }` and
`policyFields` with `@attr` paths, e.g. `"CoverageAmount": "@amount"`, `"LoanNumber": "@number"`,
`"OriginalBalance": "Balances.@original"`.
