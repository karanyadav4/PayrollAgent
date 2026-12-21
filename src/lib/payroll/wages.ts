import type { Paise } from "@/lib/money";

/** Monthly salary components, all in paise. */
export interface SalaryComponents {
  basic: Paise;
  dearnessAllowance: Paise;
  hra: Paise;
  conveyance: Paise;
  specialAllowance: Paise;
  otherAllowance: Paise;
}

export function grossMonthly(s: SalaryComponents): Paise {
  return (
    s.basic +
    s.dearnessAllowance +
    s.hra +
    s.conveyance +
    s.specialAllowance +
    s.otherAllowance
  );
}

/**
 * "Wages" as defined by the Code on Wages / Code on Social Security
 * (in force from 21 November 2025).
 *
 * Wages = basic + dearness allowance (+ retaining allowance, not modelled).
 * Everything else is treated as an excluded component. If the excluded
 * components exceed 50% of total remuneration, the excess is added back to
 * wages. In effect, wages can never be less than half of gross pay.
 *
 * This is the base for gratuity and for PF in this app. It is the
 * conservative reading that most payroll providers have adopted; have a CA
 * confirm it for your business.
 */
export function codeWages(s: SalaryComponents): Paise {
  const gross = grossMonthly(s);
  const core = s.basic + s.dearnessAllowance;
  const excluded = gross - core;
  const allowedExclusion = Math.floor(gross / 2);
  return excluded > allowedExclusion ? core + (excluded - allowedExclusion) : core;
}
