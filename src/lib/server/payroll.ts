import "server-only";
import type { Paise } from "@/lib/money";
import { computePayslip, fyMonthIndex, type Payslip } from "@/lib/payroll/payslip";
import { daysInMonth, esiPeriodStartMonth } from "@/lib/payroll/rules";
import { listEmployees, structureOn } from "./employees";

type EmployeeWithSalary = Awaited<ReturnType<typeof listEmployees>>[number];

export interface PayRunLine {
  employee: EmployeeWithSalary;
  payslip: Payslip;
  lopDays: number;
}

export interface PayRunPreview {
  year: number;
  month: number;
  lines: PayRunLine[];
  totals: { gross: Paise; deductions: Paise; netPay: Paise; employer: Paise; employerCost: Paise; tds: Paise; pf: Paise; esi: Paise; pt: Paise };
}

const utc = (y: number, m: number, d: number) => new Date(Date.UTC(y, m - 1, d));

function employedDuring(e: EmployeeWithSalary, year: number, month: number) {
  const start = utc(year, month, 1);
  const end = utc(year, month, daysInMonth(year, month));
  return e.dateOfJoining <= end && (!e.dateOfExit || e.dateOfExit >= start);
}

function payslipFor(e: EmployeeWithSalary, year: number, month: number, extra: { lopDays: number; ytd: { gross: Paise; tds: Paise }; esiCoveredEarlierInPeriod: boolean }) {
  const end = utc(year, month, daysInMonth(year, month));
  const s = structureOn(e.salaryStructures, end);
  if (!s) return null;
  return computePayslip({
    year,
    month,
    employee: {
      dateOfBirth: e.dateOfBirth,
      dateOfJoining: e.dateOfJoining,
      dateOfExit: e.dateOfExit,
      gender: e.gender,
      workState: e.workState,
      taxRegime: e.taxRegime,
      pfOptedOut: e.pfOptedOut,
      hasPan: !!e.pan,
    },
    salary: s,
    ...extra,
  });
}

/**
 * Works out a month's payroll for every employee on the books that month.
 *
 * Pay runs are not saved yet, so year-to-date figures for TDS and ESI
 * coverage are rebuilt by running the engine for each earlier month of the
 * financial year, assuming full pay with no loss-of-pay days. Once pay runs
 * are saved and locked, those saved figures should be used instead.
 */
export async function previewPayRun(businessId: string, year: number, month: number, lopDays: Record<string, number>): Promise<PayRunPreview> {
  const employees = (await listEmployees(businessId)).filter((e) => employedDuring(e, year, month));
  const fyStartYear = month >= 4 ? year : year - 1;
  const lines: PayRunLine[] = [];

  for (const e of employees) {
    const ytd = { gross: 0, tds: 0 };
    let esiCovered = false;
    let payslip: Payslip | null = null;

    for (let i = 1; i <= fyMonthIndex(month); i++) {
      const m = ((i + 2) % 12) + 1; // 1 → April … 12 → March
      const y = m >= 4 ? fyStartYear : fyStartYear + 1;
      if (m === esiPeriodStartMonth(m)) esiCovered = false;
      const isTarget = y === year && m === month;
      if (!isTarget && !employedDuring(e, y, m)) continue;

      const slip = payslipFor(e, y, m, { lopDays: isTarget ? (lopDays[e.id] ?? 0) : 0, ytd: { ...ytd }, esiCoveredEarlierInPeriod: esiCovered });
      if (!slip) continue;
      if (isTarget) {
        payslip = slip;
        break;
      }
      ytd.gross += slip.gross;
      ytd.tds += slip.deductions.tds;
      if (slip.esiCovered) esiCovered = true;
    }

    if (payslip) lines.push({ employee: e, payslip, lopDays: lopDays[e.id] ?? 0 });
  }

  const sum = (f: (p: Payslip) => Paise) => lines.reduce((acc, l) => acc + f(l.payslip), 0);
  return {
    year,
    month,
    lines,
    totals: {
      gross: sum((p) => p.gross),
      deductions: sum((p) => p.deductions.total),
      netPay: sum((p) => p.netPay),
      employer: sum((p) => p.employer.total),
      employerCost: sum((p) => p.employerCost),
      tds: sum((p) => p.deductions.tds),
      pf: sum((p) => p.deductions.pf + p.employer.epf + p.employer.eps),
      esi: sum((p) => p.deductions.esi + p.employer.esi),
      pt: sum((p) => p.deductions.professionalTax),
    },
  };
}
