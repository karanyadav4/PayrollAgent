import type { Paise } from "@/lib/money";
import { NEW_REGIME } from "./rules";

function slabTax(taxable: Paise): number {
  let tax = 0;
  let lower = 0;
  for (const [upper, rate] of NEW_REGIME.slabs) {
    if (taxable <= lower) break;
    tax += (Math.min(taxable, upper) - lower) * rate;
    lower = upper;
  }
  return tax;
}

function taxBeforeCess(taxable: Paise): number {
  let tax = slabTax(taxable);

  // Rebate: no tax up to ₹12 lakh, and marginal relief just above it so
  // tax never exceeds the income above ₹12 lakh.
  if (taxable <= NEW_REGIME.rebateIncomeLimit) {
    tax = Math.max(0, tax - Math.min(tax, NEW_REGIME.rebateMax));
  } else {
    tax = Math.min(tax, taxable - NEW_REGIME.rebateIncomeLimit);
  }

  // Surcharge with marginal relief: the extra tax from crossing a threshold
  // can't be more than the income above that threshold.
  const band = [...NEW_REGIME.surcharge].reverse().findIndex(([threshold]) => taxable > threshold);
  if (band !== -1) {
    const bands = [...NEW_REGIME.surcharge].reverse();
    const [threshold, rate] = bands[band];
    const lowerRate = bands[band + 1]?.[1] ?? 0;
    const withSurcharge = tax * (1 + rate);
    const atThreshold = slabTax(threshold) * (1 + lowerRate);
    tax = Math.min(withSurcharge, atThreshold + (taxable - threshold));
  }
  return tax;
}

/** Annual income tax under the new regime on taxable income (after standard deduction), in paise, rounded to the rupee. */
export function annualTaxNewRegime(taxable: Paise): Paise {
  const tax = taxBeforeCess(Math.max(0, taxable));
  return Math.round((tax * (1 + NEW_REGIME.cess)) / 100) * 100;
}

export interface TdsInput {
  /** Taxable salary already paid this financial year, before this month. */
  ytdGross: Paise;
  /** TDS already deducted this financial year, before this month. */
  ytdTds: Paise;
  /** This month's gross pay. */
  currentGross: Paise;
  /** Expected gross for each later month of the year (0 if leaving). */
  futureMonthlyGross: Paise;
  /** Months left in the financial year including this one (12 in April, 1 in March). */
  remainingMonths: number;
  hasPan: boolean;
}

export interface TdsResult {
  projectedAnnualGross: Paise;
  taxableIncome: Paise;
  annualTax: Paise;
  monthlyTds: Paise;
  noPanRateApplied: boolean;
}

/**
 * Monthly TDS on salary (new regime): project the year's income, work out the
 * year's tax, and spread what is still due evenly over the remaining months.
 */
export function monthlyTds(input: TdsInput): TdsResult {
  const projectedAnnualGross =
    input.ytdGross + input.currentGross + input.futureMonthlyGross * (input.remainingMonths - 1);
  const taxableIncome = Math.max(0, projectedAnnualGross - NEW_REGIME.standardDeduction);
  const annualTax = annualTaxNewRegime(taxableIncome);
  let monthly = Math.max(0, Math.round((annualTax - input.ytdTds) / input.remainingMonths / 100) * 100);

  let noPanRateApplied = false;
  if (!input.hasPan && annualTax > 0) {
    const noPan = Math.round((input.currentGross * NEW_REGIME.noPanRate) / 100) * 100;
    if (noPan > monthly) {
      monthly = noPan;
      noPanRateApplied = true;
    }
  }

  return { projectedAnnualGross, taxableIncome, annualTax, monthlyTds: monthly, noPanRateApplied };
}
