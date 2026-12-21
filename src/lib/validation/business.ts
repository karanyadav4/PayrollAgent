import { z } from "zod";
import { GSTIN_REGEX, PAN_REGEX, PHONE_REGEX, PINCODE_REGEX, STATE_CODES, TAN_REGEX } from "@/lib/india";
import { upper } from "./form";

export const businessSchema = z.object({
  name: z.string({ error: "Business name is required" }).min(2).max(120),
  legalName: z.string({ error: "Legal name is required" }).min(2).max(160),
  constitution: z.enum(["PROPRIETORSHIP", "PARTNERSHIP", "LLP", "PRIVATE_LIMITED", "OTHER"], {
    error: "Choose the type of business",
  }),
  pan: z.string({ error: "PAN is required" }).transform(upper).pipe(z.string().regex(PAN_REGEX, "PAN looks wrong (e.g. ABCDE1234F)")),
  tan: z.string().transform(upper).pipe(z.string().regex(TAN_REGEX, "TAN looks wrong (e.g. MUMA12345B)")).optional(),
  gstin: z.string().transform(upper).pipe(z.string().regex(GSTIN_REGEX, "GSTIN looks wrong")).optional(),
  addressLine1: z.string({ error: "Address is required" }).min(3).max(200),
  addressLine2: z.string().max(200).optional(),
  city: z.string({ error: "City is required" }).min(2).max(80),
  state: z.enum(STATE_CODES, { error: "Choose a state" }),
  pincode: z.string({ error: "PIN code is required" }).regex(PINCODE_REGEX, "PIN code must be 6 digits"),
  email: z.email({ error: "Enter a valid email" }),
  phone: z.string({ error: "Phone is required" }).regex(PHONE_REGEX, "Enter a 10-digit mobile number"),
  pfEstablishment: z.string().max(30).optional(),
  esiEmployerCode: z.string().max(30).optional(),
  ptRegistrationNo: z.string().max(40).optional(),
});

export type BusinessInput = z.infer<typeof businessSchema>;
