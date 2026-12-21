"use server";

import { headers } from "next/headers";
import { redirect } from "next/navigation";
import { z } from "zod";
import { isAPIError } from "better-auth/api";
import { auth } from "@/lib/auth";
import { fieldErrors, formToObject, type FormState } from "@/lib/validation/form";

const signInSchema = z.object({
  email: z.email({ error: "Enter a valid email" }),
  password: z.string({ error: "Enter your password" }).min(1),
});

const signUpSchema = z.object({
  name: z.string({ error: "Enter your name" }).min(2).max(80),
  email: z.email({ error: "Enter a valid email" }),
  password: z.string({ error: "Choose a password" }).min(10, "Use at least 10 characters"),
});

export async function signInAction(_prev: FormState, formData: FormData): Promise<FormState> {
  const parsed = signInSchema.safeParse(formToObject(formData));
  if (!parsed.success) return { errors: fieldErrors(parsed.error), values: { email: String(formData.get("email") ?? "") } };
  try {
    await auth.api.signInEmail({ body: parsed.data, headers: await headers() });
  } catch (e) {
    if (isAPIError(e)) return { message: "Email or password is incorrect.", values: { email: parsed.data.email } };
    throw e;
  }
  redirect("/dashboard");
}

export async function signUpAction(_prev: FormState, formData: FormData): Promise<FormState> {
  const parsed = signUpSchema.safeParse(formToObject(formData));
  const values = { name: String(formData.get("name") ?? ""), email: String(formData.get("email") ?? "") };
  if (!parsed.success) return { errors: fieldErrors(parsed.error), values };
  try {
    await auth.api.signUpEmail({ body: parsed.data, headers: await headers() });
  } catch (e) {
    if (isAPIError(e)) return { message: e.message || "Could not create the account.", values };
    throw e;
  }
  redirect("/onboarding");
}

export async function signOutAction() {
  await auth.api.signOut({ headers: await headers() });
  redirect("/sign-in");
}
