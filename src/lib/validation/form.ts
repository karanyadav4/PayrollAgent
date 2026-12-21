import { z } from "zod";

export type FormState = {
  ok?: boolean;
  message?: string;
  errors?: Record<string, string>;
  values?: Record<string, string>;
  /** Submission counter, used to remount the form so selects show returned values. */
  n?: number;
};

/**
 * Wraps a Server Action so each result carries a fresh submission counter.
 * React resets a form after its action runs, and a <select> does not pick up
 * a changed defaultValue on reset, so forms use `key={state.n}` to remount.
 */
export function counted(action: (prev: FormState, formData: FormData) => Promise<FormState>) {
  return async (prev: FormState, formData: FormData): Promise<FormState> => ({
    ...(await action(prev, formData)),
    n: (prev.n ?? 0) + 1,
  });
}

/** Converts FormData to a plain object of trimmed strings. Empty strings become undefined. */
export function formToObject(formData: FormData): Record<string, string | undefined> {
  const out: Record<string, string | undefined> = {};
  for (const [key, value] of formData.entries()) {
    if (key.startsWith("$ACTION")) continue;
    const v = typeof value === "string" ? value.trim() : "";
    out[key] = v === "" ? undefined : v;
  }
  return out;
}

export function rawValues(formData: FormData): Record<string, string> {
  const out: Record<string, string> = {};
  for (const [key, value] of formData.entries()) {
    if (!key.startsWith("$ACTION") && typeof value === "string") out[key] = value;
  }
  return out;
}

export function fieldErrors(error: z.ZodError): Record<string, string> {
  const out: Record<string, string> = {};
  for (const issue of error.issues) {
    const key = issue.path.join(".");
    if (!out[key]) out[key] = issue.message;
  }
  return out;
}

export const upper = (s: string) => s.toUpperCase();

/** A rupee amount typed by a person, converted to paise. */
export const rupees = (label: string) =>
  z
    .string({ error: `${label} is required` })
    .regex(/^\d{1,9}(\.\d{1,2})?$/, `${label} must be an amount like 12500 or 12500.50`)
    .transform((s) => Math.round(Number(s) * 100));

export const optionalRupees = (label: string) =>
  rupees(label).optional().transform((v) => v ?? 0);

export const isoDate = (label: string) =>
  z
    .string({ error: `${label} is required` })
    .regex(/^\d{4}-\d{2}-\d{2}$/, `${label} must be a date`)
    .transform((s) => new Date(`${s}T00:00:00Z`))
    .refine((d) => !Number.isNaN(d.getTime()), `${label} must be a valid date`);
