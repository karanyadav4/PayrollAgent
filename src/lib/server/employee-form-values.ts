import "server-only";
import type { Employee, SalaryStructure } from "@/generated/prisma/client";

const iso = (d: Date | null) => (d ? d.toISOString().slice(0, 10) : "");
const rs = (p: number) => (p === 0 ? "" : (p / 100).toString());

export function employeeToFormValues(e: Employee, s?: SalaryStructure): Record<string, string> {
  const out: Record<string, string> = {};
  for (const [k, v] of Object.entries(e)) {
    if (typeof v === "string") out[k] = v;
  }
  out.dateOfBirth = iso(e.dateOfBirth);
  out.dateOfJoining = iso(e.dateOfJoining);
  out.dateOfExit = iso(e.dateOfExit);
  if (e.pfOptedOut) out.pfOptedOut = "on";
  if (s) {
    out.salaryEffectiveFrom = iso(s.effectiveFrom);
    out.basic = (s.basic / 100).toString();
    out.dearnessAllowance = rs(s.dearnessAllowance);
    out.hra = rs(s.hra);
    out.conveyance = rs(s.conveyance);
    out.specialAllowance = rs(s.specialAllowance);
    out.otherAllowance = rs(s.otherAllowance);
    out.restrictPfToCeiling = s.restrictPfToCeiling ? "on" : "off";
  }
  return out;
}
