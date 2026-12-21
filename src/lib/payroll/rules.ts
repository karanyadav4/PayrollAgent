/**
 * Statutory rates and limits used by the pay-run engine.
 *
 * Every number that comes from law or a government notification lives here,
 * so a rule change is a one-file update. Amounts are in paise.
 *
 * Researched December 2026. Have a CA confirm these before paying real
 * salaries; see docs/MVP-SPEC.md for sources and caveats.
 */
import type { Paise } from "@/lib/money";

const R = (rupees: number): Paise => Math.round(rupees * 100);

// ---------------------------------------------------------------------------
// Provident Fund (EPF & MP Act / Code on Social Security)
// ---------------------------------------------------------------------------

/** The ceiling rose from ₹15,000 to ₹25,000 with effect from 17 Sep 2026. */
export const PF_CEILING_CHANGE = { date: { year: 2026, month: 9, day: 17 }, before: R(15_000), after: R(25_000) };

export const PF_RATES = {
  employee: 0.12,
  employer: 0.12,
  /** Part of the employer's 12% that goes to the pension scheme, on wages up to the ceiling. */
  eps: 0.0833,
  edli: 0.005,
  admin: 0.005,
  /** Employer EPS contributions stop once the member turns 58. */
  epsMaxAge: 58,
};

/**
 * PF wage ceiling for a month. September 2026 straddles the change, so it is
 * prorated by days (1–16 at ₹15,000, 17–30 at ₹25,000) and rounded to the
 * nearest rupee, as EPFO guidance for that month's ECR describes.
 */
export function pfCeiling(year: number, month: number): Paise {
  const { date, before, after } = PF_CEILING_CHANGE;
  const key = year * 100 + month;
  const changeKey = date.year * 100 + date.month;
  if (key < changeKey) return before;
  if (key > changeKey) return after;
  const days = daysInMonth(year, month);
  const daysBefore = date.day - 1;
  const blended = (before * daysBefore + after * (days - daysBefore)) / days;
  return Math.round(blended / 100) * 100;
}

// ---------------------------------------------------------------------------
// ESI
// ---------------------------------------------------------------------------

export const ESI = {
  /** Employees with monthly gross wages up to this are covered. */
  wageCeiling: R(21_000),
  employeeRate: 0.0075,
  employerRate: 0.0325,
  /** Employees whose average daily wage is up to this pay no employee share. */
  employeeExemptDailyWage: R(176),
};

/** ESI contribution periods: April–September and October–March. */
export function esiPeriodStartMonth(month: number): number {
  return month >= 4 && month <= 9 ? 4 : 10;
}

// ---------------------------------------------------------------------------
// Income tax: new regime, FY 2026-27 (tax year 2026-27)
// ---------------------------------------------------------------------------

export const NEW_REGIME = {
  standardDeduction: R(75_000),
  /** [upper limit of slab, rate]. The last slab has no upper limit. */
  slabs: [
    [R(4_00_000), 0],
    [R(8_00_000), 0.05],
    [R(12_00_000), 0.1],
    [R(16_00_000), 0.15],
    [R(20_00_000), 0.2],
    [R(24_00_000), 0.25],
    [Infinity, 0.3],
  ] as [number, number][],
  /** Taxable income up to this pays no tax (rebate up to ₹60,000), with marginal relief above it. */
  rebateIncomeLimit: R(12_00_000),
  rebateMax: R(60_000),
  /** [income above which it applies, rate]. Capped at 25% in the new regime. */
  surcharge: [
    [R(50_00_000), 0.1],
    [R(1_00_00_000), 0.15],
    [R(2_00_00_000), 0.25],
  ] as [number, number][],
  cess: 0.04,
  /** TDS when the employee has no PAN, if higher than the normal rate. */
  noPanRate: 0.2,
};

// ---------------------------------------------------------------------------
// Professional tax (state laws). Monthly amounts.
// ---------------------------------------------------------------------------

type Gender = "MALE" | "FEMALE" | "OTHER";

export interface PtRule {
  /** Returns the PT for the month given the month's gross pay. */
  amount: (gross: Paise, month: number, gender: Gender) => Paise;
  /** False where sources disagree and the table needs checking against the state notification. */
  verified: boolean;
}

/** [upper limit of slab (inclusive), amount]. */
function slab(table: [number, number][], gross: Paise): Paise {
  for (const [limit, amount] of table) if (gross <= limit) return amount;
  return table[table.length - 1][1];
}

export const PROFESSIONAL_TAX: Record<string, PtRule> = {
  MH: {
    verified: true,
    amount: (gross, month, gender) => {
      if (gender === "FEMALE") {
        if (gross <= R(25_000)) return 0;
        return month === 2 ? R(300) : R(200);
      }
      if (gross <= R(7_500)) return 0;
      if (gross <= R(10_000)) return R(175);
      return month === 2 ? R(300) : R(200);
    },
  },
  KA: {
    verified: false,
    amount: (gross) => slab([[R(24_999), 0], [Infinity, R(200)]], gross),
  },
  TG: {
    verified: true,
    amount: (gross) => slab([[R(15_000), 0], [R(20_000), R(150)], [Infinity, R(200)]], gross),
  },
  AP: {
    verified: true,
    amount: (gross) => slab([[R(14_999), 0], [R(19_999), R(150)], [Infinity, R(200)]], gross),
  },
  WB: {
    verified: true,
    amount: (gross) =>
      slab([[R(10_000), 0], [R(15_000), R(110)], [R(25_000), R(130)], [R(40_000), R(150)], [Infinity, R(200)]], gross),
  },
  GJ: {
    verified: false,
    amount: (gross) => slab([[R(11_999), 0], [Infinity, R(200)]], gross),
  },
};

/** States and UTs that levy no professional tax on salaries. */
export const NO_PT_STATES = new Set(["AN", "AR", "CH", "DH", "DL", "GA", "HP", "HR", "LA", "LD", "RJ", "UP", "UT"]);

// ---------------------------------------------------------------------------

export function daysInMonth(year: number, month: number): number {
  return new Date(Date.UTC(year, month, 0)).getUTCDate();
}
