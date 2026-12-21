import "server-only";
import { db } from "@/lib/db";
import type { SalaryStructure } from "@/generated/prisma/client";

/** The salary structure in force on a date: latest effectiveFrom on or before it. */
export function structureOn<T extends Pick<SalaryStructure, "effectiveFrom">>(structures: T[], date: Date): T | undefined {
  return structures
    .filter((s) => s.effectiveFrom <= date)
    .sort((a, b) => b.effectiveFrom.getTime() - a.effectiveFrom.getTime())[0];
}

export async function listEmployees(businessId: string) {
  return db.employee.findMany({
    where: { businessId },
    include: { salaryStructures: { orderBy: { effectiveFrom: "desc" } } },
    orderBy: [{ status: "asc" }, { employeeCode: "asc" }],
  });
}

export async function getEmployee(businessId: string, id: string) {
  return db.employee.findFirst({
    where: { id, businessId },
    include: { salaryStructures: { orderBy: { effectiveFrom: "desc" } } },
  });
}
