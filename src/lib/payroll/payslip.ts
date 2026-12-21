import { roundToRupee, ceilToRupee, type Paise } from "@/lib/money";
import { codeWages, grossMonthly, type SalaryComponents } from "./wages";
import { monthlyTds, type TdsResult } from "./income-tax";
import { ESI, NO_PT_STATES, PF_RATES, PROFESSIONAL_TAX, daysInMonth, pfCeiling } from "./rules";

export interface PayslipInput {
  year: number;
  /** 1 = January … 12 = December */
  month: number;
  employee: {
    dateOfBirth: Date;
    dateOfJoining: Date;
    dateOfExit?: Date | null;
    gender: "MALE" | "FEMALE" | "OTHER";
    workState: string;
    taxRegime: "NEW" | "OLD";
    pfOptedOut: boolean;
    hasPan: boolean;
  };
  /** The full monthly salary structure in force for the month. */
  salary: SalaryComponents & { restrictPfToCeiling: boolean };
  /** Loss-of-pay days in the month. */
  lopDays?: number;
  /** True if the employee was covered by ESI at the start of this ESI contribution period. */
  esiCoveredEarlierInPeriod?: boolean;
  /** Earlier months of the same financial year. */
  ytd?: { gross: Paise; tds: Paise };
}

export interface Payslip {
  daysInMonth: number;
  daysEmployed: number;
  payableDays: number;
  earnings: SalaryComponents;
  gross: Paise;
  deductions: { pf: Paise; esi: Paise; professionalTax: Paise; tds: Paise; total: Paise };
  employer: { epf: Paise; eps: Paise; edli: Paise; pfAdmin: Paise; esi: Paise; total: Paise };
  netPay: Paise;
  /** Gross + employer contributions. */
  employerCost: Paise;
  pfWage: Paise;
  esiCovered: boolean;
  tds: TdsResult | null;
  /** Things the reviewer should know about. */
  warnings: string[];
  /** Problems that make this payslip unsafe to pay as-is. */
  blockers: string[];
}

const utc = (y: number, m: number, d: number) => new Date(Date.UTC(y, m - 1, d));

function ageOn(dob: Date, date: Date): number {
  let age = date.getUTCFullYear() - dob.getUTCFullYear();
  const beforeBirthday =
    date.getUTCMonth() < dob.getUTCMonth() ||
    (date.getUTCMonth() === dob.getUTCMonth() && date.getUTCDate() < dob.getUTCDate());
  if (beforeBirthday) age -= 1;
  return age;
}

/** Financial-year position: April is month 1 of 12. */
export function fyMonthIndex(month: number): number {
  return month >= 4 ? month - 3 : month + 9;
}

export function computePayslip(input: PayslipInput): Payslip {
  const { year, month, employee: emp, salary } = input;
  const warnings: string[] = [];
  const blockers: string[] = [];

  // --- Days ---------------------------------------------------------------
  const dim = daysInMonth(year, month);
  const monthStart = utc(year, month, 1);
  const monthEnd = utc(year, month, dim);
  const firstDay = emp.dateOfJoining > monthStart ? emp.dateOfJoining : monthStart;
  const lastDay = emp.dateOfExit && emp.dateOfExit < monthEnd ? emp.dateOfExit : monthEnd;
  const daysEmployed = lastDay < firstDay ? 0 : Math.round((lastDay.getTime() - firstDay.getTime()) / 86_400_000) + 1;
  const lop = Math.max(0, Math.min(input.lopDays ?? 0, daysEmployed));
  if ((input.lopDays ?? 0) > daysEmployed) warnings.push(`Loss-of-pay days capped at ${daysEmployed}, the days employed this month.`);
  const payableDays = daysEmployed - lop;

  // --- Earnings (each component prorated and rounded to the rupee) ---------
  const prorate = (p: Paise) => roundToRupee((p * payableDays) / dim);
  const earnings: SalaryComponents = {
    basic: prorate(salary.basic),
    dearnessAllowance: prorate(salary.dearnessAllowance),
    hra: prorate(salary.hra),
    conveyance: prorate(salary.conveyance),
    specialAllowance: prorate(salary.specialAllowance),
    otherAllowance: prorate(salary.otherAllowance),
  };
  const gross = grossMonthly(earnings);
  const fullGross = grossMonthly(salary);

  // --- Provident Fund -------------------------------------------------------
  let pf = 0, epf = 0, eps = 0, edli = 0, pfAdmin = 0, pfWage = 0;
  if (!emp.pfOptedOut && gross > 0) {
    const ceiling = pfCeiling(year, month);
    const wages = codeWages(earnings);
    const cappedWage = Math.min(wages, ceiling);
    pfWage = salary.restrictPfToCeiling ? cappedWage : wages;
    pf = roundToRupee(pfWage * PF_RATES.employee);
    const employerTotal = roundToRupee(pfWage * PF_RATES.employer);
    const epsEligible = ageOn(emp.dateOfBirth, monthStart) < PF_RATES.epsMaxAge;
    eps = epsEligible ? roundToRupee(cappedWage * PF_RATES.eps) : 0;
    epf = employerTotal - eps;
    edli = roundToRupee(cappedWage * PF_RATES.edli);
    pfAdmin = roundToRupee(pfWage * PF_RATES.admin);
    if (!epsEligible) warnings.push("Aged 58 or over: the employer's whole 12% goes to EPF, none to EPS.");
  }

  // --- ESI ------------------------------------------------------------------
  const esiCovered = gross > 0 && (fullGross <= ESI.wageCeiling || !!input.esiCoveredEarlierInPeriod);
  let esiEmployee = 0, esiEmployer = 0;
  if (esiCovered) {
    const lowDailyWage = payableDays > 0 && gross / payableDays <= ESI.employeeExemptDailyWage;
    esiEmployee = lowDailyWage ? 0 : ceilToRupee(gross * ESI.employeeRate);
    esiEmployer = ceilToRupee(gross * ESI.employerRate);
    if (fullGross > ESI.wageCeiling) {
      warnings.push("Salary is above ₹21,000 but ESI continues until the end of the current contribution period.");
    }
  }

  // --- Professional tax -----------------------------------------------------
  let professionalTax = 0;
  const pt = PROFESSIONAL_TAX[emp.workState];
  if (pt) {
    professionalTax = gross > 0 ? pt.amount(gross, month, emp.gender) : 0;
    if (!pt.verified) warnings.push(`Professional tax table for ${emp.workState} still needs checking against the state notification.`);
  } else if (!NO_PT_STATES.has(emp.workState)) {
    blockers.push(`Professional tax for ${emp.workState} is not configured yet; none was deducted.`);
  }

  // --- TDS ------------------------------------------------------------------
  let tds: TdsResult | null = null;
  if (emp.taxRegime === "OLD") {
    blockers.push("Old tax regime is not supported yet; no TDS was calculated.");
  } else {
    const remainingMonths = 12 - fyMonthIndex(month) + 1;
    const leaving = !!emp.dateOfExit && emp.dateOfExit <= monthEnd;
    tds = monthlyTds({
      ytdGross: input.ytd?.gross ?? 0,
      ytdTds: input.ytd?.tds ?? 0,
      currentGross: gross,
      futureMonthlyGross: leaving ? 0 : fullGross,
      remainingMonths,
      hasPan: emp.hasPan,
    });
    if (tds.noPanRateApplied) warnings.push("No PAN on record, so TDS is at least 20% of gross.");
  }
  const tdsAmount = tds?.monthlyTds ?? 0;

  // --- Totals ---------------------------------------------------------------
  const deductionsTotal = pf + esiEmployee + professionalTax + tdsAmount;
  const employerTotal = epf + eps + edli + pfAdmin + esiEmployer;
  const netPay = gross - deductionsTotal;
  if (netPay < 0) blockers.push("Deductions are more than gross pay.");

  return {
    daysInMonth: dim,
    daysEmployed,
    payableDays,
    earnings,
    gross,
    deductions: { pf, esi: esiEmployee, professionalTax, tds: tdsAmount, total: deductionsTotal },
    employer: { epf, eps, edli, pfAdmin, esi: esiEmployer, total: employerTotal },
    netPay,
    employerCost: gross + employerTotal,
    pfWage,
    esiCovered,
    tds,
    warnings,
    blockers,
  };
}
