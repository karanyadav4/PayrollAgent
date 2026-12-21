import { describe, expect, it } from "vitest";
import { computePayslip, type PayslipInput } from "./payslip";
import { pfCeiling } from "./rules";

const d = (s: string) => new Date(`${s}T00:00:00Z`);
const R = (r: number) => Math.round(r * 100);

const zero = { basic: 0, dearnessAllowance: 0, hra: 0, conveyance: 0, specialAllowance: 0, otherAllowance: 0 };

type Overrides = Partial<Omit<PayslipInput, "salary" | "employee">> & {
  salary?: Partial<PayslipInput["salary"]>;
  employee?: Partial<PayslipInput["employee"]>;
};

function input(over: Overrides): PayslipInput {
  return {
    year: 2026,
    month: 12,
    lopDays: 0,
    ...over,
    employee: {
      dateOfBirth: d("1992-05-10"),
      dateOfJoining: d("2019-09-01"),
      dateOfExit: null,
      gender: "FEMALE",
      workState: "MH",
      taxRegime: "NEW",
      pfOptedOut: false,
      hasPan: true,
      ...over.employee,
    },
    salary: { ...zero, restrictPfToCeiling: true, ...over.salary } as PayslipInput["salary"],
  };
}

describe("pfCeiling", () => {
  it("is ₹15,000 before September 2026 and ₹25,000 after", () => {
    expect(pfCeiling(2026, 8)).toBe(R(15_000));
    expect(pfCeiling(2026, 10)).toBe(R(25_000));
  });
  it("is prorated by days in September 2026", () => {
    // 16 days at 15,000 and 14 days at 25,000 → 19,666.67 → 19,667
    expect(pfCeiling(2026, 9)).toBe(R(19_667));
  });
});

describe("computePayslip: hand-worked payslips", () => {
  it("Maharashtra, ₹60,000 gross, low basic, December 2026", () => {
    // Basic 25,000 + HRA 20,000 + Special 15,000 = 60,000.
    // Wages (50% rule) = 30,000; PF wage capped at 25,000.
    // Employee PF 3,000. EPS 8.33% of 25,000 = 2,082.50 → 2,083. EPF (employer) 917.
    // EDLI 125, admin 125. No ESI (above 21,000). PT (female, >25,000) 200.
    // TDS: Apr–Nov paid 50,000 a month = 4,00,000; projected 4,00,000 + 4 × 60,000 = 6,40,000;
    // taxable 5,65,000 → rebate → 0.
    const p = computePayslip(
      input({ salary: { basic: R(25_000), hra: R(20_000), specialAllowance: R(15_000) }, ytd: { gross: R(4_00_000), tds: 0 } }),
    );
    expect(p.payableDays).toBe(31);
    expect(p.gross).toBe(R(60_000));
    expect(p.pfWage).toBe(R(25_000));
    expect(p.deductions).toEqual({ pf: R(3_000), esi: 0, professionalTax: R(200), tds: 0, total: R(3_200) });
    expect(p.employer).toEqual({ epf: R(917), eps: R(2_083), edli: R(125), pfAdmin: R(125), esi: 0, total: R(3_250) });
    expect(p.netPay).toBe(R(56_800));
    expect(p.employerCost).toBe(R(63_250));
    expect(p.tds?.taxableIncome).toBe(R(5_65_000));
    expect(p.blockers).toEqual([]);
  });

  it("Telangana, ₹20,000 gross, covered by ESI", () => {
    // Basic 10,000 + HRA 6,000 + Special 4,000. Wages 10,000 (exactly half of gross).
    // PF 1,200; EPS 833; EPF 367; EDLI 50; admin 50.
    // ESI employee 0.75% = 150; employer 3.25% = 650. PT (15,001–20,000) 150.
    const p = computePayslip(
      input({ employee: { workState: "TG", gender: "MALE" }, salary: { basic: R(10_000), hra: R(6_000), specialAllowance: R(4_000) } }),
    );
    expect(p.esiCovered).toBe(true);
    expect(p.deductions).toEqual({ pf: R(1_200), esi: R(150), professionalTax: R(150), tds: 0, total: R(1_500) });
    expect(p.employer).toEqual({ epf: R(367), eps: R(833), edli: R(50), pfAdmin: R(50), esi: R(650), total: R(1_950) });
    expect(p.netPay).toBe(R(18_500));
  });

  it("prorates a mid-month joiner with a loss-of-pay day", () => {
    // Joined 11 Dec → 21 days employed, 1 LOP → 20 payable of 31.
    // Basic 31,000 × 20/31 = 20,000; HRA 15,500 × 20/31 = 10,000.
    const p = computePayslip(
      input({ employee: { dateOfJoining: d("2026-12-11") }, salary: { basic: R(31_000), hra: R(15_500) }, lopDays: 1 }),
    );
    expect(p.daysEmployed).toBe(21);
    expect(p.payableDays).toBe(20);
    expect(p.earnings.basic).toBe(R(20_000));
    expect(p.earnings.hra).toBe(R(10_000));
    expect(p.gross).toBe(R(30_000));
    expect(p.deductions.pf).toBe(R(2_400)); // 12% of 20,000
  });

  it("uses the blended ceiling in September 2026", () => {
    const p = computePayslip(input({ year: 2026, month: 9, salary: { basic: R(30_000) } }));
    expect(p.pfWage).toBe(R(19_667));
    expect(p.deductions.pf).toBe(R(2_360));
  });

  it("charges PF on full wages when the ceiling restriction is off", () => {
    const p = computePayslip(input({ salary: { basic: R(40_000), restrictPfToCeiling: false } }));
    expect(p.deductions.pf).toBe(R(4_800));
    expect(p.employer.eps).toBe(R(2_083)); // EPS stays on the ceiling
    expect(p.employer.epf).toBe(R(4_800 - 2_083));
  });

  it("skips PF for an excluded employee", () => {
    const p = computePayslip(input({ employee: { pfOptedOut: true }, salary: { basic: R(40_000) } }));
    expect(p.deductions.pf).toBe(0);
    expect(p.employer.total).toBe(0);
  });

  it("puts the whole employer share into EPF from age 58", () => {
    const p = computePayslip(input({ employee: { dateOfBirth: d("1966-01-15") }, salary: { basic: R(25_000) } }));
    expect(p.employer.eps).toBe(0);
    expect(p.employer.epf).toBe(R(3_000));
  });

  it("keeps ESI until the period ends after a raise above ₹21,000", () => {
    const p = computePayslip(input({ salary: { basic: R(22_000) }, esiCoveredEarlierInPeriod: true, employee: { workState: "DL" } }));
    expect(p.esiCovered).toBe(true);
    expect(p.deductions.esi).toBe(R(165));
    expect(p.warnings.join()).toMatch(/contribution period/);
  });

  it("charges ₹300 PT in February in Maharashtra", () => {
    const p = computePayslip(input({ year: 2027, month: 2, employee: { gender: "MALE" }, salary: { basic: R(30_000) } }));
    expect(p.deductions.professionalTax).toBe(R(300));
  });

  it("flags an unconfigured PT state and the old tax regime as blockers", () => {
    const p = computePayslip(input({ employee: { workState: "KL", taxRegime: "OLD" }, salary: { basic: R(30_000) } }));
    expect(p.blockers).toHaveLength(2);
    expect(p.tds).toBeNull();
  });

  it("pays nothing for a month before joining", () => {
    const p = computePayslip(input({ employee: { dateOfJoining: d("2027-01-05") }, salary: { basic: R(30_000) } }));
    expect(p.gross).toBe(0);
    expect(p.netPay).toBe(0);
    expect(p.employer.total).toBe(0);
  });

  it("deducts monthly TDS for a high earner", () => {
    // ₹2,00,000 a month from April: annual tax 2,92,500 → 24,375 a month
    const p = computePayslip(input({ year: 2026, month: 4, employee: { workState: "DL" }, salary: { basic: R(1_00_000), hra: R(50_000), specialAllowance: R(50_000) } }));
    expect(p.deductions.tds).toBe(R(24_375));
  });
});
