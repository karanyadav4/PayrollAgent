"use server";

import { redirect } from "next/navigation";
import { revalidatePath } from "next/cache";
import { db } from "@/lib/db";
import { businessSchema } from "@/lib/validation/business";
import { fieldErrors, formToObject, rawValues, type FormState } from "@/lib/validation/form";
import { requireBusiness, requireUser } from "./session";

function nullify<T extends Record<string, unknown>>(data: T) {
  // Optional fields left blank should clear the stored value.
  return Object.fromEntries(Object.entries(data).map(([k, v]) => [k, v === undefined ? null : v]));
}

export async function createBusinessAction(_prev: FormState, formData: FormData): Promise<FormState> {
  const user = await requireUser();
  const parsed = businessSchema.safeParse(formToObject(formData));
  if (!parsed.success) return { errors: fieldErrors(parsed.error), values: rawValues(formData) };

  const existing = await db.membership.findFirst({ where: { userId: user.id } });
  if (existing) redirect("/dashboard");
  if ((await db.business.count()) > 0) {
    return { message: "A business is already set up on this installation.", values: rawValues(formData) };
  }

  await db.business.create({
    data: {
      ...parsed.data,
      members: { create: { userId: user.id, role: "OWNER" } },
    },
  });
  redirect("/dashboard");
}

export async function updateBusinessAction(_prev: FormState, formData: FormData): Promise<FormState> {
  const { business } = await requireBusiness();
  const parsed = businessSchema.safeParse(formToObject(formData));
  if (!parsed.success) return { errors: fieldErrors(parsed.error), values: rawValues(formData) };

  await db.business.update({ where: { id: business.id }, data: nullify(parsed.data) });
  revalidatePath("/", "layout");
  return { ok: true, message: "Business profile saved.", values: rawValues(formData) };
}
