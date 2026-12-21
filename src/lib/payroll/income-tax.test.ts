import { describe, expect, it } from "vitest";
import { annualTaxNewRegime, monthlyTds } from "./income-tax";

const L = (lakh: number) => Math.round(lakh * 1_00_000 * 100);
const R = (r: number) => Math.round(r * 100);

describe("annualTaxNewRegime (FY 2026-27)", () => {
  it("is zero up to ₹12 lakh taxable income because of the rebate", () => {
    expect(annualTaxNewRegime(L(4))).toBe(0);
    expect(annualTaxNewRegime(L(5.65))).toBe(0);
    expect(annualTaxNewRegime(L(12))).toBe(0);
  });

  it("applies marginal relief just above ₹12 lakh", () => {
    // Slab tax on 12.1L is 61,500 but relief caps it at 10,000 + 4% cess
    expect(annualTaxNewRegime(L(12.1))).toBe(R(10_400));
  });

  it("taxes ₹23.25 lakh by the slabs plus cess", () => {
    // 20,000 + 40,000 + 60,000 + 80,000 + 81,250 = 2,81,250; + 4% = 2,92,500
    expect(annualTaxNewRegime(L(23.25))).toBe(R(2_92_500));
  });

  it("adds 10% surcharge above ₹50 lakh", () => {
    // 3,00,000 + 30% of 36L = 13,80,000; +10% = 15,18,000; +4% = 15,78,720
    expect(annualTaxNewRegime(L(60))).toBe(R(15_78_720));
  });

  it("applies surcharge marginal relief just above ₹50 lakh", () => {
    // Tax at 50L is 10,80,000; at 50.1L capped at 10,80,000 + 10,000 = 10,90,000; +4%
    expect(annualTaxNewRegime(L(50.1))).toBe(R(11_33_600));
  });
});

describe("monthlyTds", () => {
  it("spreads the year's tax evenly from April", () => {
    const r = monthlyTds({ ytdGross: 0, ytdTds: 0, currentGross: R(2_00_000), futureMonthlyGross: R(2_00_000), remainingMonths: 12, hasPan: true });
    expect(r.projectedAnnualGross).toBe(L(24));
    expect(r.taxableIncome).toBe(L(23.25));
    expect(r.monthlyTds).toBe(R(24_375));
  });

  it("catches up after a mid-year raise", () => {
    // 8 months at 1.5L paid with 0 TDS so far; raise to 2L for the last 4
    const r = monthlyTds({ ytdGross: R(12_00_000), ytdTds: 0, currentGross: R(2_00_000), futureMonthlyGross: R(2_00_000), remainingMonths: 4, hasPan: true });
    // Projected 20L, taxable 19.25L: 20k + 40k + 60k + 65,000 = 1,85,000 + 4% = 1,92,400; / 4
    expect(r.annualTax).toBe(R(1_92_400));
    expect(r.monthlyTds).toBe(R(48_100));
  });

  it("deducts 20% when there is no PAN and tax is due", () => {
    const r = monthlyTds({ ytdGross: 0, ytdTds: 0, currentGross: R(1_50_000), futureMonthlyGross: R(1_50_000), remainingMonths: 12, hasPan: false });
    expect(r.noPanRateApplied).toBe(true);
    expect(r.monthlyTds).toBe(R(30_000));
  });

  it("deducts nothing without PAN when no tax is due", () => {
    const r = monthlyTds({ ytdGross: 0, ytdTds: 0, currentGross: R(50_000), futureMonthlyGross: R(50_000), remainingMonths: 12, hasPan: false });
    expect(r.monthlyTds).toBe(0);
  });
});
