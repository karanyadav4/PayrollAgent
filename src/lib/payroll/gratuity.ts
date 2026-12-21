import type { Paise } from "@/lib/money";

/** Statutory ceiling on gratuity: ₹20,00,000. */
export const GRATUITY_CAP: Paise = 20_00_000 * 100;

export interface ServiceLength {
  years: number;
  months: number;
  days: number;
}

/** Calendar years, months and days between two dates (end exclusive). */
export function serviceLength(from: Date, to: Date): ServiceLength {
  if (to < from) return { years: 0, months: 0, days: 0 };
  let totalMonths =
    (to.getUTCFullYear() - from.getUTCFullYear()) * 12 + (to.getUTCMonth() - from.getUTCMonth());
  if (addMonths(from, totalMonths) > to) totalMonths -= 1;
  const anchor = addMonths(from, totalMonths);
  const days = Math.round((to.getTime() - anchor.getTime()) / 86_400_000);
  return { years: Math.floor(totalMonths / 12), months: totalMonths % 12, days };
}

/** Adds calendar months, clamping to the last day of a shorter month. */
function addMonths(date: Date, months: number): Date {
  const y = date.getUTCFullYear();
  const m = date.getUTCMonth() + months;
  const lastDay = new Date(Date.UTC(y, m + 1, 0)).getUTCDate();
  return new Date(Date.UTC(y, m, Math.min(date.getUTCDate(), lastDay)));
}

export interface GratuityInput {
  dateOfJoining: Date;
  /** Date of exit, or the date to value the liability at. */
  asOf: Date;
  /** Last drawn monthly wages (Code definition, see codeWages) in paise. */
  monthlyWages: Paise;
  employmentType: "PERMANENT" | "FIXED_TERM";
}

export interface GratuityResult {
  eligible: boolean;
  service: ServiceLength;
  /** Years counted in the formula: completed years, plus one if the extra part is more than six months. */
  countedYears: number;
  /** Amount payable if the employee left on `asOf` (0 when not eligible). */
  amount: Paise;
  /** Amount the formula gives regardless of eligibility, useful as an accrued liability. */
  accrued: Paise;
  capped: boolean;
}

/**
 * Gratuity under the Code on Social Security, 2020:
 *   15/26 × last drawn monthly wages × years of service
 * - Permanent staff qualify after 5 years of continuous service.
 * - Fixed-term staff qualify after 1 year.
 * - A part year of more than six months counts as a full year.
 * - Capped at ₹20 lakh.
 *
 * Not modelled: death or disablement (no minimum service), the
 * "4 years 240 days" judicial reading of continuous service, and
 * businesses covered by a more generous gratuity scheme.
 */
export function calculateGratuity(input: GratuityInput): GratuityResult {
  const service = serviceLength(input.dateOfJoining, input.asOf);
  const partBeyondSixMonths = service.months > 6 || (service.months === 6 && service.days > 0);
  const countedYears = service.years + (partBeyondSixMonths ? 1 : 0);

  const minYears = input.employmentType === "FIXED_TERM" ? 1 : 5;
  const eligible = service.years >= minYears;

  const raw = Math.round((input.monthlyWages * 15 * countedYears) / 26);
  const capped = raw > GRATUITY_CAP;
  const accrued = Math.min(raw, GRATUITY_CAP);

  return {
    eligible,
    service,
    countedYears,
    amount: eligible ? accrued : 0,
    accrued,
    capped,
  };
}
