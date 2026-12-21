import { describe, expect, it } from "vitest";
import { codeWages, grossMonthly } from "./wages";

const zero = { basic: 0, dearnessAllowance: 0, hra: 0, conveyance: 0, specialAllowance: 0, otherAllowance: 0 };

describe("codeWages (50% rule)", () => {
  it("uses basic + DA when it is at least half of gross", () => {
    const s = { ...zero, basic: 30_000_00, hra: 15_000_00, specialAllowance: 5_000_00 };
    expect(grossMonthly(s)).toBe(50_000_00);
    expect(codeWages(s)).toBe(30_000_00);
  });

  it("tops wages up to half of gross when basic is too low", () => {
    // Gross 50,000, basic 15,000 → excluded 35,000, allowed 25,000, add back 10,000
    const s = { ...zero, basic: 15_000_00, hra: 20_000_00, specialAllowance: 15_000_00 };
    expect(codeWages(s)).toBe(25_000_00);
  });

  it("counts DA as wages", () => {
    const s = { ...zero, basic: 10_000_00, dearnessAllowance: 5_000_00, hra: 5_000_00 };
    expect(codeWages(s)).toBe(15_000_00);
  });
});
