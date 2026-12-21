# PayrollAgent MVP spec

_Last updated: 21 December 2026_

## What "MVP" means here

An MVP (minimum viable product) is the smallest version of the app that does
the core job end to end, well enough for a real business to rely on it. For
PayrollAgent, that job is:

> A small Indian business owner sets up their business, adds their employees,
> runs payroll each month, and gets correct net pay, statutory deductions and
> employer costs.

Anything that doesn't help with that job waits until the core is proven. The
rule of thumb: **if a calculation is wrong, the business pays penalties and
staff lose trust. If a nice-to-have screen is missing, nobody loses money.**
So the MVP spends its effort on getting the numbers right and tested.

## Who it's for

- One business (single-tenant) to start. The data model already scopes
  everything by business, so selling it to many businesses later is an
  extension, not a rewrite.
- Under 50 employees, paid monthly.
- India only. Employees on the **new income tax regime** (the default).

## In scope

| Area | What the MVP does |
| --- | --- |
| Sign-in | Email and password. The first person to sign up becomes the owner; sign-up then closes. |
| Business profile | Name, legal name, type of business, PAN, TAN, GSTIN, address, PF / ESI / PT registration numbers. |
| Dashboard | Active headcount, monthly gross payroll, accrued gratuity liability, employees with missing records, upcoming work anniversaries. |
| Employee records | Personal details, joining and exit dates, job details, work state, PAN, last 4 digits of Aadhaar, UAN, ESI number, tax regime, bank details. |
| Salary structure | Monthly basic, DA, HRA, conveyance, special and other allowances, with dated revisions so past months keep the old salary. |
| Gratuity | Eligibility, years counted and amount payable or accrued, per employee and in total. |
| Pay-run preview | A screen that runs the engine for any month, takes loss-of-pay days per employee, and shows each payslip, totals and anything that needs fixing. Not saved yet. |
| Pay-run engine | For a month: gross pay (prorated for joiners, leavers and loss-of-pay days), employee PF, ESI, professional tax and TDS, employer PF / EPS / EDLI / admin charges and ESI, net pay and total employer cost. Covered by automated tests worked out by hand. |

## Out of scope for the MVP (and why)

| Left out | Why |
| --- | --- |
| Attendance and leave | You chose to leave these out. The pay run takes "loss-of-pay days" as a number instead. |
| Invoicing | You chose to leave this out. |
| Old tax regime | Needs investment declarations and proofs (80C, HRA exemption, etc.), which is a project of its own. Employees can be marked "old regime" but the engine will refuse to compute them until it is built. |
| Payslip PDFs, bank transfer files, PF ECR / ESI / Form 24Q / Form 16 exports | These are outputs of a correct pay run. Build them next, once the numbers are trusted. |
| Multiple businesses, invited users and roles | Needed to sell the product. Not needed to run one business. |
| Reimbursements, bonus, arrears, loans, variable pay | Common but not universal. Add once the fixed-salary run is solid. |
| Labour Welfare Fund, Tamil Nadu half-yearly PT | State-specific edge cases. |

## Statutory rules the engine uses

These are researched from current sources but **must be checked by a CA
before you pay real salaries**. Each rule lives in one file
(`src/lib/payroll/rules.ts`) so it can be updated in one place.

| Rule | Value | Notes |
| --- | --- | --- |
| "Wages" (labour codes, in force 21 Nov 2025) | Basic + DA, topped up so it is never below 50% of gross | Used for PF and gratuity. |
| PF wage ceiling | ₹15,000 up to 16 Sep 2026, ₹25,000 from 17 Sep 2026 | September 2026 is prorated by days. |
| PF rates | Employee 12%. Employer 12%, of which 8.33% goes to EPS (on wages up to the ceiling) and the rest to EPF. EDLI 0.5% and admin 0.5% on top. | EPS stops at age 58. |
| ESI | Employee 0.75%, employer 3.25%, when gross is ₹21,000 or less | Once covered, an employee stays covered until the end of the contribution period (Apr–Sep, Oct–Mar). |
| Income tax (new regime, FY 2026-27) | Slabs 0 / 5 / 10 / 15 / 20 / 25 / 30% at ₹4L steps up to ₹24L. Standard deduction ₹75,000. Rebate up to ₹60,000 (no tax up to ₹12L taxable income, with marginal relief above). 4% cess. | Budget 2026 kept the slabs unchanged. |
| Professional tax | Maharashtra, Karnataka, Telangana, West Bengal, Gujarat, Andhra Pradesh tables | Other states either have no PT or are not configured yet; the pay run says so instead of silently using zero. |
| Gratuity | 15/26 × last monthly wages × years; 5 years for permanent staff, 1 year for fixed-term; part year over 6 months counts as a year; capped at ₹20 lakh | |

## Data protection choices

- Full Aadhaar numbers are **not** stored, only the last 4 digits. Storing
  full Aadhaar brings legal obligations a small business doesn't need.
- Bank account numbers are masked on screen. They are not yet encrypted at
  rest in the database; that should be done before the app holds real data
  for other businesses.

## Tech stack

| Part | Choice | Why |
| --- | --- | --- |
| App | Next.js 16 (App Router) + TypeScript | One codebase for UI and server, easy to host. |
| Database | PostgreSQL via Prisma 7 | Reliable, works with every host; Prisma gives typed queries and migrations. |
| Auth | Better Auth | Open source, keeps users in our own database, supports adding roles and organisations later. |
| Styling | Tailwind CSS 4 | Fast to build plain, clean screens. |
| Tests | Vitest | Fast unit tests for the calculation engine. |

Money is always stored and calculated as whole paise (integers), never as
floating-point rupees.

## How work is delivered

- Nothing is developed on `main`.
- Each piece of work gets its own branch under `cc/` (for example
  `cc/mvp-foundation`, `cc/payrun-engine`) and a pull request.
- You review and approve the pull request, then it is merged into `main`.

## After the MVP (suggested order)

1. Save pay runs: draft, review, approve and lock a month.
2. Payslip PDFs and a bank transfer file.
3. Statutory exports: PF ECR, ESI return, TDS (Form 24Q) and Form 16.
4. Old tax regime with investment declarations.
5. Invited users and roles, then multiple businesses for selling the product.
