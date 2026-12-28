# Payroll Rules - Covenant/Sigook Platform (Canada)

How pay stubs are generated and how earnings and deductions are actually computed.

**Source of truth:**
- `Covenant.Api/Covenant.Core.BL/Services/Accounting/PayStubs/PayStubService.cs` — pay stub generation (`Generate` → `GeneratePayStubForWorker`, `CreateManualPayStub`)
- `Covenant.Api/Covenant.Documents/Services/GeneratePayStubPdf.cs` — pay stub PDF (QuestPDF, MediatR handler), cached in the paystubs blob container by `PayStubService.GetPayStubPdf`
- `Covenant.Api/Covenant.Core.BL/Services/Accounting/TimesheetCalculatorService.cs` — hours breakdown, amounts, deductions
- `Covenant.Api/Covenant.Infrastructure/Repositories/Accounting/Deductions/DeductionsRepository.cs` — CPP/tax lookup tables
- `Covenant.Api/Covenant.Common/Configuration/Rates.cs` + `Covenant.Api/appsettings.json` (`Rates` section) — multipliers
- Hours/timesheet rules (breaks, holiday gate, overtime thresholds, statutory holiday catalog): see `TIMESHEET_RULES.md`

---

## Entry Points

- `PayStubService.Generate(agencyIds, workerIds)` iterates sequentially (plain `foreach`, no locking) over each worker and calls `GeneratePayStubForWorker`. The whole batch aborts on the first worker failure (`PayStubService.cs:217-222`: `if (!result) return result;`) — remaining workers are skipped.
- `PayStubService.CreateManualPayStub` — independent path that builds a pay stub from manually entered items (supports a `PayVacations` flag and an explicit `Vacations` item type) instead of approved timesheets. Like the timesheet path, reimbursement items are excluded from gross and added back into net (`totalPaid = totalEarnings - totalDeductions + reimbursements`).
- **USA agencies never generate pay stubs.** "Generate PayStub" (`GET .../WorkersReadyForPayStub`) and `Generate` both read `TimesheetRepository.TimeSheetsPendingPayStub`, which drops timesheets whose company belongs to an agency with a billing location in the USA (same rule as `InvoiceCountryStrategyResolver`). Those timesheets keep `TimeSheetTotalPayroll` null; only invoicing uses them.
- `PayStubNumber` (`PS-{number:0000}-{yy}`), `CreatedAt` and the T4/CRA report file names take "now" from the injected `TimeProvider`.

---

## Generation Flow

`PayStubService.GeneratePayStubForWorker`:

1. Load approved timesheets for the worker (`TimesheetRepository.GetTimeSheetForCreatingPayStubs`). If none exist, return early.
2. Get the next sequential pay stub number (`payStubRepository.GetNextPayStubNumbers(1)`). Format: `PS-{number:0000}-{yy}` (`PayStubService.GeneratePayStubNumber`, PayStubService.cs:836).
3. Main loop — timesheets are processed as:

   ```
   Week groups (Sunday–Saturday, ordered by week number)
     └── Request groups (grouped by RequestId within each week)
          └── Days (ordered by date within each request)
   ```

   Overtime accumulates **per request per week**, never across requests: the `ref accumulatedHours` variable resets for each request group.

   For each day:
   1. `TimesheetCalculatorService.CalculateHoursBreakdown` splits hours into Regular / OtherRegular / Overtime / Holiday (see `TIMESHEET_RULES.md`), tracking the weekly threshold via `ref accumulatedHours`.
   2. Wage amounts per hour type (`missingRate` falls back to `workerRate` when not set or ≤ 0; all amounts rounded via `DefaultMoneyRound()`):
      - `regularAmount = workerRate * regularHours`
      - `otherRegularAmount = workerRate * otherRegularHours`
      - `overtimeAmount = workerRate * overtimeMultiplier * overtimeHours`
      - `holidayAmount = workerRate * holidayMultiplier * holidayHours`
      - `missingAmount = missingRate * missingHours`
      - `missingOvertimeAmount = missingRate * overtimeMultiplier * missingOvertimeHours`
   3. A `TimeSheetTotalPayroll` entity is created (`calculatorService.CreateTimeSheetTotalPayrollEntity`) storing the hours breakdown, linked back to the original TimeSheet.
   4. Hours are accumulated into dictionaries **keyed by rate** (only when the corresponding amount > 0), so workers with multiple rates get separate line items — one `PayStubItem` per (item type, rate) pair is created later.
   5. Extras accumulate per day: **bonuses** grouped by description, **reimbursements** grouped by description, and one `PayStubOtherDeduction` per timesheet with `DeductionsOthers > 0`.
   6. One `PayStubWageDetail` is created per day/timesheet — per-day traceability used downstream for queries that navigate PayStub → WageDetail → TimeSheetTotal → TimeSheet → WorkerRequest.
4. Public-holiday entitlement is evaluated per week (see below).
5. Dictionaries and extras become `PayStubItem`s; zero-total items are filtered out.
6. Totals, deductions, net pay, payment date; save (`payStubRepository.Create` + `SaveChangesAsync`).

---

## Earnings (PayStubItem types)

| Item | Rate used | Source |
|------|-----------|--------|
| Regular | `WorkerRate` | Hours up to both thresholds |
| OtherRegular | `WorkerRate` (straight rate) | Hours beyond `TimeLimits.MaxHoursWeek` (44 h) that are not yet overtime |
| Overtime | `WorkerRate × Rates.OverTime` (1.5) | Hours beyond the request's `OvertimeStartsAfter` |
| StatutoryWorkedHoliday | `WorkerRate × Rates.Holiday` (1.5) | All hours of a timesheet with `IsHoliday && HolidayIsPaid`, where `HolidayIsPaid = CompanyProfile.PaidHolidays && Request.HolidayIsPaid` (see `TIMESHEET_RULES.md`) |
| StatutoryHoliday | Flat amount | Public-holiday pay for a holiday the worker did not work |
| Missing | `MissingRateWorker` (falls back to `WorkerRate` when ≤ 0) | `TimeSheet.MissingHours` |
| MissingOvertime | `MissingRateWorker × Rates.OverTime` | `TimeSheet.MissingHoursOvertime` |
| BonusOthers | Flat amount | `TimeSheet.BonusOrOthers`, grouped by description |
| Reimbursement | Flat amount | `TimeSheet.Reimbursements` — **excluded from gross**, added back into net |

**Night shift is not computed**: `CalculateHoursBreakdown` does not compute it (TimesheetCalculatorService.cs:80 comment) and `GeneratePayStubForWorker` hardcodes `nightShift: 0` (PayStubService.cs:336).

### Two-tier hours example (verified against `CalculateHoursBreakdown`)

`MaxHoursWeek = 44`, request configured with `OvertimeStartsAfter = 50`, worker logs 55 h in one week on one request:

- Regular: 44 h × WorkerRate
- OtherRegular: 6 h (44→50) × WorkerRate (straight rate, separate line item)
- Overtime: 5 h (50→55) × WorkerRate × 1.5

When `OvertimeStartsAfter == MaxHoursWeek` (the common case, default 44), OtherRegular is zero and everything past 44 h is overtime.

For pay stubs the threshold is read **once from the first timesheet of the whole batch** (`PayStubService.cs:237`, used at `:279`); the per-timesheet value itself is resolved as `JobPositionRate.OvertimeStartsAfter ?? ProvinceSetting.OvertimeStartsAfter ?? CompanyProfile.OvertimeStartsAfter` (`TimeSheetRepository.cs:275-279`).

---

## Gross, Vacations, Total Earnings

From PayStubService.cs:400-405:

```
GrossPayment  = Σ all PayStubItems except type Reimbursement
Vacations     = GrossPayment × Rates.Vacations   (0.04)
TotalEarnings = GrossPayment + Vacations
```

- Gross therefore includes Regular, OtherRegular, Overtime, worked-holiday, Missing, MissingOvertime, statutory-holiday and bonus items. Public-holiday pay is **already inside gross** — never add it again on top of TotalEarnings.
- Vacation pay is a flat 4% (`Rates:Vacations` in appsettings.json). There is no "6% after 5 years" logic.

---

## Public Holiday Pay (holiday not worked)

Evaluated per week in `GeneratePayStubForWorker` (PayStubService.cs:346-366) against the `Holiday` catalog table (`CatalogRepository.GetHolidaysInWeek`). For each holiday in the week:

1. **Entitlement flags** from `payStubRepository.GetWorkerRegularWages(workerProfileId, holiday, qualifyingDays)`: `HolidayWasPaid` (already paid in a prior pay stub — `PayStubPublicHolidays` lookup), `CustomPublicHolidayValue` (per-WorkerProfile × per-holiday override from `WorkerProfileHolidays.StatPaidWorker`, `PayStubRepository.cs:114-117`), `IsEntitledToReceiveHolidayPay` (worked at least one qualifying day around the holiday — day before, the holiday, or day after; `DateExtensions.GetRangeOfDaysWorkerMustWorkToReceiveHolidayPay`).
2. **Base wage** (`HolidayPayBase`) from `TimesheetCalculatorService.CalculateHolidayPayBase`: the worker's **regular wages** (regular + other-regular + missing hours at regular rate) over the **four work weeks before** the holiday's work week, **plus 4% vacation pay** computed over the full gross of that window (including overtime and worked-holiday premium, since vacation pay accrues on all wages). Per the Ontario ESA definition of "regular wages", **overtime pay, worked-holiday premium pay (1.5×) and missing-overtime pay are excluded** from the base — hours above the weekly threshold drop out entirely, they are not re-added at straight time. The window is computed with `holiday.GetEnd()` (last Saturday of the week before the holiday's Sunday–Saturday week) and `.GetStart()` (four weeks earlier). Source is the approved timesheets, not previously generated pay stubs, so the amount does not depend on generation order.
3. **Resolution** via `RegularWageWorker.CalculateAmount()` (Covenant.Common/Models/Accounting/PayStubs/RegularWageWorker.cs:16-35), evaluated in order:
   1. Holiday already paid on a previous pay stub → $0.
   2. Custom value > 0 configured → that amount.
   3. Worker not entitled (no qualifying day worked) → $0.
   4. Otherwise: `Amount = HolidayPayBase / 20`.

Example: worker earned $880 regular + $120 overtime in the prior four weeks → vacation pay = 4% × $1,000 = $40 → ($880 + $40) / 20 = **$46.00** (the $120 of overtime pay is excluded from the base).

Working ON the holiday is a separate flow: those hours are paid as StatutoryWorkedHoliday at 1.5× (see table above).

---

## Deductions

All computed by `TimesheetCalculatorService.CalculateDeductions` (TimesheetCalculatorService.cs:40-70) on **TotalEarnings**.

### Payment frequency

Derived from the pay stub's week span (`DateExtensions.GetNumberOfWeeksIn` between `dateWorkBegins` and `dateWorkEnd`, adjusted to Sunday–Saturday week boundaries):

| numberOfWeeks | `PayPeriod` used |
|---------------|------------------|
| 1 | `Weekly` |
| 2 | `BiWeekly` |
| 3 | `SemiMonthly` |
| other | `Monthly` |

### CPP — database lookup, no formula

`DeductionsRepository.GetCpp(earnings, year, payPeriod)`: single row of `CppDeductions` where `earnings >= From && earnings <= To`, returns the stored `Cpp` amount. There is **no** 5.95% formula, no basic exemption, no annual maximum in code. `Rates.CanadaPensionPlan` (0.051) exists in configuration but is **not used** for the CPP pay stub deduction.

### EI — the only formula, with the rate of the year

```
Ei = TotalEarnings × EiRates.Rate   (the row of the payment date year, else the latest year before it)
```

`DeductionsRepository.GetEiRate(year)` reads the `EiRates` table (one row per year: `Rate`, `MaximumInsurableEarnings`, `MaximumAnnualPremium`). A year without a row falls back to the most recent year before it, so a new year keeps working with the previous rate until its CRA file is imported; a year before the first row gets `0`. Seeded: 2025 = 1.64 %, 2026 = 1.63 %. The rate no longer comes from configuration.

The yearly maximums are stored but **not applied**: no maximum insurable earnings cap is implemented.

### Federal / Provincial tax — database lookup

`DeductionsRepository.GetTax(earnings, year, payPeriod, taxType, category)`: single row of `TaxDeductions` where `earnings >= From && earnings < To` for the pay-period earnings **directly** (no annualization), returning the column for the worker's claim code (`TaxCategory` Cc0–Cc10, default `Cc1`). Rows are keyed by year, `PayPeriod` and `TaxType`; provincial rows have no province column (not per-province in code).

### Per-worker overrides — `WorkerProfileTaxCategory`

`Covenant.Common/Entities/Workers/WorkerProfileTaxCategory.cs` (1:1 with WorkerProfile), applied in `CalculateDeductions`:

| Field | Effect |
|-------|--------|
| `Cpp` (decimal?) | Replaces the CPP table lookup with a fixed amount (e.g. 0 for subcontractors) |
| `Ei` (decimal?) | Replaces the EI formula with a fixed amount |
| `FederalCategory` / `ProvincialCategory` | Claim-code column used in the tax lookups (`Cc0` yields $0 rows) |

This is the real subcontractor / no-deduction mechanism. There are **no** age-based CPP/EI exceptions in code.

### Other deductions and net pay

From PayStubService.cs:414-423:

```
TotalDeductions = Cpp + Ei + FederalTax + ProvincialTax + Σ DeductionsOthers (from timesheets)
TotalPaid       = TotalEarnings − TotalDeductions + Σ Reimbursements
```

Reimbursements are added back because they are not taxable income. `TimeSheet.AddDeductionsOthers` validates each deduction to the 0–1000 range.

---

## Payment Date

`PayStubService`: if the pay stub has wage details (timesheet-driven) → `DateExtensions.GetPaymentDateForExternalWorkers` (Friday of the week **after** the last work week); otherwise `GetPaymentDateForInternalWorkers` (Friday of the work week itself). When that Friday is January 1, both return December 31, so the payment stays in the year that ends. No other holiday moves the payment date.

The **year of the payment date** is the year of the pay stub everywhere: the CPP, EI and tax tables used for its deductions, the YTD block, the worker portal's year filter and YTD card, and the T4 and CRA reports. A manual pay stub for December 27, 2026 – January 2, 2027 is paid on December 31, 2026 and belongs to 2026.

---

## Key Entities

| Entity | Granularity | Purpose |
|--------|-------------|---------|
| `PayStub` | One per worker per pay period | The pay stub itself with all totals |
| `PayStubItem` | One per type per unique rate | Line items shown on the pay stub (consolidated) |
| `PayStubWageDetail` | One per day/timesheet | Per-day breakdown for traceability back to timesheets |
| `TimeSheetTotalPayroll` | One per day/timesheet | Hours breakdown stored per timesheet |
| `PayStubPublicHoliday` | One per statutory holiday | Holiday pay calculated from regular wages |
| `PayStubOtherDeduction` | One per timesheet with deductions | Additional deductions from timesheets |

## Data Flow Diagram

```
Approved Timesheets
       │
       ▼
┌─────────────────────────────────────┐
│  Loop: Week → Request → Day        │
│                                     │
│  For each day:                      │
│  ├─ CalculateHoursBreakdown()       │
│  ├─ Calculate amounts per type      │
│  ├─ CreateTimeSheetTotalPayroll()   │
│  ├─ Accumulate hours by rate ───────┼──► Dictionaries (rate → hours)
│  ├─ Accumulate extras ──────────────┼──► bonusGroups, reimbursementGroups, otherDeductions
│  └─ Create PayStubWageDetail ───────┼──► allWageDetails (per-day trace)
│                                     │
│  For each week:                     │
│  └─ Get public holidays ────────────┼──► publicHolidays
└─────────────────────────────────────┘
       │
       ▼
Dictionaries + extras ──► PayStubItems (consolidated line items)
       │
       ▼
Calculate: gross (excl. reimbursements) → vacations → totalEarnings
       │
       ▼
calculatorService.CalculateDeductions(totalEarnings, weeks, year, worker)
       │
       ▼
Net pay = totalEarnings - totalDeductions + reimbursements
       │
       ▼
Build PayStub entity with all children → Save
```

---

## Pay Stub PDF

- Rendered by `GeneratePayStubPdf` and stored in the paystubs blob container by `PayStubService.GetPayStubPdf`; `PayStub.PdfGeneratedAt` is set the first time the PDF is stored or found in blob storage.
- Once it is set, the agency list and the worker list (`api/worker/paystubs`, plus the Activity summary's last pay stub) return `PdfUrl`, a read-only SAS URL valid for 1 hour (file name `PayStub {PayStubNumber}.pdf`), and Sigook.Web opens it directly. Without it, Download renders, stores and marks the PDF. Sigook.App still downloads through `GET api/worker/paystubs/{id}/pdf`.
- Regenerate: only the agency can rebuild a stored PDF ("Regenerate PDF" → `POST api/agency/accounting/paystubs/{id}/pdf/regenerate`, `PayStubService.RegeneratePayStubPdf`). It deletes the blob and renders again from current data. Workers only download what is stored.
- YTD block: `IPayStubRepository.GetYtdSummary(workerProfileId, paymentYear, endDate, numberId)` adds the worker's pay stubs paid in the same year (`PaymentDate`) whose `DateWorkEnd` is before this one's, plus those ending the same day with `NumberId` ≤ this one's. A regenerated old pay stub therefore keeps the YTD it had when issued. The worker portal's YTD card (`GetYtdSummaryForWorker`) is different: it adds everything paid in the year.

## Tax Table Maintenance

CPP and tax brackets are **database rows** in two consolidated tables (`CppDeduction` and `TaxDeduction` entities in `Covenant.Common/Entities/Accounting/Deductions/`), keyed by year plus a `PayPeriod` discriminator (`Weekly`, `BiWeekly`, `SemiMonthly`, `Monthly`); `TaxDeduction` adds a `TaxType` discriminator (`Federal`, `Provincial`) — not code constants.

Bracket lookups differ by concept and that is intentional: CPP matches `earnings >= From && earnings <= To`, taxes match `earnings >= From && earnings < To`.

### From the CRA PDF, through blob storage

The CPP and income tax tables and the EI rate are loaded from the PDFs the CRA publishes (T4032), with no manual transcription in between:

1. The PDF is dropped in the `cra-tables` blob container, named `<CPP|TAX> <WEEKLY|BIWEEKLY|SEMIMONTHLY|MONTHLY> <YYYY>.pdf` or `EI <YYYY>.pdf` (space, `_` or `-` as separator, case-insensitive). The year must be between 2000 and 2100.

   | Blob name | Imports |
   |---|---|
   | `CPP WEEKLY 2026.pdf` | weekly CPP contributions for 2026 |
   | `CPP BI-WEEKLY 2026.pdf` | bi-weekly CPP (`BIWEEKLY`, `BI_WEEKLY` and `BI-WEEKLY` all work) |
   | `TAX MONTHLY 2026.pdf` | monthly federal **and** provincial income tax — one file carries both |
   | `tax_semi-monthly_2026.pdf` | semi-monthly income tax (lower case and `_` are fine) |
   | `EI 2027.pdf` | the 2027 EI premium rate and yearly maximums (the CRA "EI premiums" file; it has no pay period) |

   Rejected, reported to Teams and never sent to the API: `FEDERAL MONTHLY 2026.pdf` (only `CPP` and `TAX` exist — the tax file is not split by tax type), `TAX MONTHLY 2026.xlsx` (only PDF), `TAX MONTHLY.pdf` (the year is mandatory), `TAX ANNUAL 2026.pdf` (annual is not a supported pay period), `EI WEEKLY 2027.pdf` (EI takes no pay period).

   **The name is the only source of the pay period and the year — nothing is read from the contents of the file.** Uploading the monthly PDF as `TAX WEEKLY 2026.pdf` stores the monthly brackets as the weekly table and every weekly pay stub of that year comes out wrong, with no error anywhere. Rename before uploading, not after.
2. The `CraTableUploaded` blob trigger in `Sigook.Functions`, started by Event Grid within seconds of the upload, reads the table, the pay period and the year from that name. A name that does not follow the convention is reported to Teams and never reaches the API.
3. The function calls `POST api/jobs/deductions/Cpp/Blob` or `POST api/jobs/deductions/Tax/Blob` (`CraTables:CppApiUrl` / `CraTables:TaxApiUrl`) with the blob name, the pay period and the year, authenticated with the same client credentials as the scheduled tasks.
4. `DeductionImportService` downloads the blob and `CraPdfParser` (PdfPig) reads it. A table that fails validation is rejected and the stored one is left untouched:
   - **CPP** — the parser reads the four `From - To  CPP` blocks printed on every line; `ValidateCpp` demands brackets starting at `0.00`, contiguous (`From == previous To + 0.01`), never overlapping and never lowering the contribution.
   - **Income tax** — one file holds both tax types: the federal pages first, the provincial ones after, each page titled accordingly and laid out as a `CC 0` to `CC 10` header with the amounts right aligned under each claim code and nothing printed where no tax is withheld. The parser takes the tax type from the page title and the claim code from the horizontal position of each amount. `ValidateTax` demands both tables to be present, to start at `0.00`, to be contiguous (`From == previous To`, the upper bound is exclusive) and every claim code to grow with the earnings and never lose its amount once the withholding starts.
   - **EI** — the parser reads "The premium rate for YYYY is N %", "Yearly maximum insurable earnings are $…" and "Yearly maximum employee premiums are $…". `ValidateEi` demands the year printed in the file to match the year of the blob name (so the EI file is the one exception where the contents are checked against the name), a rate between 0 and 10 %, positive maximums, and `MaximumInsurableEarnings × Rate` rounded to cents to equal `MaximumAnnualPremium`.
   - **Minimum size** — a table with fewer than `MinimumCppBrackets = 1000` CPP rows or `MinimumTaxBrackets = 200` tax rows is rejected (`DeductionImportService.cs:24-25`).
5. `DeductionsRepository.ImportCpp` / `ImportTax` (`year, payPeriod, rows, yearsKept`) write the table for that year and pay period in a single transaction. The income tax import replaces both tax types at once. The EI import creates or updates the row of its year (`POST api/jobs/deductions/Ei/Blob`).

**Retention: two years** (CPP and income tax; EI rates are kept forever, one small row per year). The import does not wipe the table — it only replaces the year being imported and deletes the years older than `DeductionImportService.YearsKept` (2), per pay period. Importing `CPP WEEKLY 2027.pdf` leaves 2027 and 2026 in place and drops 2025 and earlier. Pay stubs of the previous year keep resolving their brackets; older years are gone on purpose. Re-importing the same year is idempotent, and re-importing an obsolete year only adds that year — the next current-year import purges it.

The 2026 weekly CPP table is 8,928 brackets, from `0.00 - 67.30` to `9344.62 - 9354.61` ($552.30). The 2026 monthly income tax file is 385 brackets per tax type, `0 - 1601` to `24227 - 24363` federal and `0 - 1682` to `24308 - 24444` provincial; earnings above the last bracket are not covered by the CRA tables.

---

## T4

`PayStubService.GenerateT4(from, to)` only produces an **Excel summary** of pay stubs (ClosedXML workbook), exposed via `ReportsController` (Covenant.Api/Controllers/Agencies/Accounting/ReportsController.cs:81). A second CRA report exists: `PayStubService.GenerateCraPayroll` (PayStubService.cs:87-98) produces `CRA_Payroll_{year}.xlsx`, exposed at `GET .../cra-payroll` (ReportsController.cs:102). No CRA slip generation or T4A/contractor handling exists.
