"use server";

import { redirect } from "next/navigation";
import { revalidatePath } from "next/cache";
import { Prisma } from "@/generated/prisma/client";
import { db } from "@/lib/db";
import { employeeSchema, type EmployeeInput } from "@/lib/validation/employee";
import { fieldErrors, formToObject, rawValues, type FormState } from "@/lib/validation/form";
import { requireBusiness } from "./session";
import { structureOn } from "./employees";

type NullableOptional<T> = {
  [K in keyof T]-?: undefined extends T[K] ? Exclude<T[K], undefined> | null : T[K];
};

function split(input: EmployeeInput) {
  const {
    salaryEffectiveFrom,
    basic,
    dearnessAllowance,
    hra,
    conveyance,
    specialAllowance,
    otherAllowance,
    restrictPfToCeiling,
    ...employee
  } = input;
  const salary = { basic, dearnessAllowance, hra, conveyance, specialAllowance, otherAllowance, restrictPfToCeiling };
  const withNulls = Object.fromEntries(Object.entries(employee).map(([k, v]) => [k, v === undefined ? null : v])) as NullableOptional<typeof employee>;
  return {
    employee: { ...withNulls, status: input.dateOfExit && input.dateOfExit <= new Date() ? ("EXITED" as const) : ("ACTIVE" as const) },
    salary,
    salaryEffectiveFrom,
  };
}

function duplicateCode(e: unknown) {
  return e instanceof Prisma.PrismaClientKnownRequestError && e.code === "P2002";
}

export async function createEmployeeAction(_prev: FormState, formData: FormData): Promise<FormState> {
  const { business } = await requireBusiness();
  const parsed = employeeSchema.safeParse(formToObject(formData));
  if (!parsed.success) return { errors: fieldErrors(parsed.error), values: rawValues(formData) };
  const { employee, salary, salaryEffectiveFrom } = split(parsed.data);

  let id: string;
  try {
    const created = await db.employee.create({
      data: {
        ...employee,
        businessId: business.id,
        salaryStructures: { create: { ...salary, effectiveFrom: salaryEffectiveFrom } },
      },
    });
    id = created.id;
  } catch (e) {
    if (duplicateCode(e)) return { errors: { employeeCode: "This employee code is already used" }, values: rawValues(formData) };
    throw e;
  }
  revalidatePath("/employees");
  redirect(`/employees/${id}`);
}

export async function updateEmployeeAction(id: string, _prev: FormState, formData: FormData): Promise<FormState> {
  const { business } = await requireBusiness();
  const existing = await db.employee.findFirst({
    where: { id, businessId: business.id },
    include: { salaryStructures: true },
  });
  if (!existing) return { message: "Employee not found." };

  const parsed = employeeSchema.safeParse(formToObject(formData));
  if (!parsed.success) return { errors: fieldErrors(parsed.error), values: rawValues(formData) };
  const { employee, salary, salaryEffectiveFrom } = split(parsed.data);

  const current = structureOn(existing.salaryStructures, new Date(8640000000000000));
  const salaryChanged =
    !current ||
    current.effectiveFrom.getTime() !== salaryEffectiveFrom.getTime() ||
    (Object.keys(salary) as (keyof typeof salary)[]).some((k) => current[k] !== salary[k]);

  try {
    await db.$transaction(async (tx) => {
      await tx.employee.update({ where: { id }, data: employee });
      if (salaryChanged) {
        // A revision with the same effective date replaces that revision;
        // a new date adds a revision and keeps history for past pay runs.
        await tx.salaryStructure.upsert({
          where: { employeeId_effectiveFrom: { employeeId: id, effectiveFrom: salaryEffectiveFrom } },
          create: { ...salary, employeeId: id, effectiveFrom: salaryEffectiveFrom },
          update: salary,
        });
      }
    });
  } catch (e) {
    if (duplicateCode(e)) return { errors: { employeeCode: "This employee code is already used" }, values: rawValues(formData) };
    throw e;
  }
  revalidatePath("/employees");
  redirect(`/employees/${id}`);
}
