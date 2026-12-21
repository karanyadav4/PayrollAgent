import { describe, expect, it } from "vitest";
import { calculateGratuity, GRATUITY_CAP, serviceLength } from "./gratuity";

const d = (s: string) => new Date(`${s}T00:00:00Z`);

describe("serviceLength", () => {
  it("counts whole years, months and days", () => {
    expect(serviceLength(d("2020-01-15"), d("2026-08-20"))).toEqual({ years: 6, months: 7, days: 5 });
    expect(serviceLength(d("2020-01-31"), d("2020-03-01"))).toEqual({ years: 0, months: 1, days: 1 });
  });
});

describe("calculateGratuity", () => {
  it("applies 15/26 × wages × years for a permanent employee past 5 years", () => {
    // 7 years 3 months → 7 counted years. 26,000 × 15/26 × 7 = 1,05,000
    const r = calculateGratuity({
      dateOfJoining: d("2019-09-01"),
      asOf: d("2026-12-01"),
      monthlyWages: 26_000_00,
      employmentType: "PERMANENT",
    });
    expect(r.eligible).toBe(true);
    expect(r.countedYears).toBe(7);
    expect(r.amount).toBe(1_05_000_00);
  });

  it("rounds a part year above six months up to a full year", () => {
    // 6 years 8 months → 7 counted years
    const r = calculateGratuity({
      dateOfJoining: d("2020-04-01"),
      asOf: d("2026-12-01"),
      monthlyWages: 26_000_00,
      employmentType: "PERMANENT",
    });
    expect(r.countedYears).toBe(7);
  });

  it("does not round up exactly six months", () => {
    const r = calculateGratuity({
      dateOfJoining: d("2020-06-01"),
      asOf: d("2026-12-01"),
      monthlyWages: 26_000_00,
      employmentType: "PERMANENT",
    });
    expect(r.countedYears).toBe(6);
  });

  it("is not payable to a permanent employee under 5 years but still accrues", () => {
    const r = calculateGratuity({
      dateOfJoining: d("2023-01-01"),
      asOf: d("2026-12-01"),
      monthlyWages: 52_000_00,
      employmentType: "PERMANENT",
    });
    expect(r.eligible).toBe(false);
    expect(r.amount).toBe(0);
    expect(r.accrued).toBe(1_20_000_00); // 52,000 × 15/26 × 4
  });

  it("pays a fixed-term employee after one year", () => {
    const r = calculateGratuity({
      dateOfJoining: d("2025-10-01"),
      asOf: d("2026-12-01"),
      monthlyWages: 26_000_00,
      employmentType: "FIXED_TERM",
    });
    expect(r.eligible).toBe(true);
    expect(r.amount).toBe(15_000_00);
  });

  it("caps at ₹20 lakh", () => {
    const r = calculateGratuity({
      dateOfJoining: d("1990-01-01"),
      asOf: d("2026-12-01"),
      monthlyWages: 5_00_000_00,
      employmentType: "PERMANENT",
    });
    expect(r.amount).toBe(GRATUITY_CAP);
    expect(r.capped).toBe(true);
  });
});
