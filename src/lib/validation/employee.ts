import { z } from "zod";
import { IFSC_REGEX, PAN_REGEX, PHONE_REGEX, PINCODE_REGEX, STATE_CODES, UAN_REGEX } from "@/lib/india";
import { isoDate, optionalRupees, rupees, upper } from "./form";

export const employeeSchema = z
  .object({
    employeeCode: z.string({ error: "Employee code is required" }).min(1).max(20),
    firstName: z.string({ error: "First name is required" }).min(1).max(60),
    lastName: z.string({ error: "Last name is required" }).min(1).max(60),
    dateOfBirth: isoDate("Date of birth"),
    gender: z.enum(["MALE", "FEMALE", "OTHER"], { error: "Choose a gender" }),
    fatherOrSpouseName: z.string().max(120).optional(),
    email: z.email({ error: "Enter a valid email" }).optional(),
    phone: z.string({ error: "Phone is required" }).regex(PHONE_REGEX, "Enter a 10-digit mobile number"),
    addressLine1: z.string({ error: "Address is required" }).min(3).max(200),
    addressLine2: z.string().max(200).optional(),
    city: z.string({ error: "City is required" }).min(2).max(80),
    state: z.enum(STATE_CODES, { error: "Choose a state" }),
    pincode: z.string({ error: "PIN code is required" }).regex(PINCODE_REGEX, "PIN code must be 6 digits"),
    emergencyContact: z.string().max(120).optional(),

    designation: z.string({ error: "Designation is required" }).min(1).max(80),
    department: z.string().max(80).optional(),
    employmentType: z.enum(["PERMANENT", "FIXED_TERM"]),
    dateOfJoining: isoDate("Joining date"),
    dateOfExit: isoDate("Exit date").optional(),
    workState: z.enum(STATE_CODES, { error: "Choose the state the employee works in" }),

    pan: z.string().transform(upper).pipe(z.string().regex(PAN_REGEX, "PAN looks wrong (e.g. ABCDE1234F)")).optional(),
    aadhaarLast4: z.string().regex(/^\d{4}$/, "Enter only the last 4 digits").optional(),
    uan: z.string().regex(UAN_REGEX, "UAN is 12 digits").optional(),
    esiIpNumber: z.string().regex(/^\d{10}$/, "ESI IP number is 10 digits").optional(),
    taxRegime: z.enum(["NEW", "OLD"]),
    pfOptedOut: z.literal("on").optional().transform((v) => v === "on"),

    bankAccountName: z.string().max(120).optional(),
    bankAccountNumber: z.string().regex(/^\d{9,18}$/, "Account number is 9 to 18 digits").optional(),
    bankIfsc: z.string().transform(upper).pipe(z.string().regex(IFSC_REGEX, "IFSC looks wrong (e.g. HDFC0001234)")).optional(),
    bankName: z.string().max(80).optional(),

    salaryEffectiveFrom: isoDate("Salary effective date").optional(),
    basic: rupees("Basic"),
    dearnessAllowance: optionalRupees("DA"),
    hra: optionalRupees("HRA"),
    conveyance: optionalRupees("Conveyance"),
    specialAllowance: optionalRupees("Special allowance"),
    otherAllowance: optionalRupees("Other allowance"),
    restrictPfToCeiling: z.literal("on").optional().transform((v) => v === "on"),
  })
  .refine((v) => !v.dateOfExit || v.dateOfExit >= v.dateOfJoining, {
    path: ["dateOfExit"],
    message: "Exit date can't be before joining date",
  })
  .refine((v) => v.dateOfJoining > v.dateOfBirth, {
    path: ["dateOfJoining"],
    message: "Joining date must be after date of birth",
  })
  .refine((v) => v.basic > 0, { path: ["basic"], message: "Basic must be more than zero" })
  // A blank effective date means the salary applies from the joining date.
  .transform((v) => ({ ...v, salaryEffectiveFrom: v.salaryEffectiveFrom ?? v.dateOfJoining }));

export type EmployeeInput = z.infer<typeof employeeSchema>;
