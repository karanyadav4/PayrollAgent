"use client";

import { useActionState, useMemo, useState, type FormEvent } from "react";
import { INDIAN_STATES } from "@/lib/india";
import { formatINR, rupeesToPaise } from "@/lib/money";
import { codeWages, grossMonthly, type SalaryComponents } from "@/lib/payroll/wages";
import { counted, type FormState } from "@/lib/validation/form";
import { Button, Field, FormMessage, Input, Select } from "./ui";

type Action = (prev: FormState, formData: FormData) => Promise<FormState>;

const SALARY_FIELDS = ["basic", "dearnessAllowance", "hra", "conveyance", "specialAllowance", "otherAllowance"] as const;

function readSalary(form: HTMLFormElement): SalaryComponents {
  const data = new FormData(form);
  const get = (k: string) => {
    const raw = String(data.get(k) ?? "").trim();
    if (!raw) return 0;
    try {
      return rupeesToPaise(raw);
    } catch {
      return 0;
    }
  };
  return Object.fromEntries(SALARY_FIELDS.map((k) => [k, get(k)])) as unknown as SalaryComponents;
}

function StateSelect({ name, value }: { name: string; value?: string }) {
  return (
    <Select name={name} defaultValue={value ?? ""} required>
      <option value="" disabled>
        Choose…
      </option>
      {INDIAN_STATES.map(([code, label]) => (
        <option key={code} value={code}>
          {label}
        </option>
      ))}
    </Select>
  );
}

export function EmployeeForm({ action, initial, submitLabel }: { action: Action; initial?: Record<string, string>; submitLabel: string }) {
  const [state, formAction, pending] = useActionState(useMemo(() => counted(action), [action]), { values: initial });
  const v = state.values ?? {};
  const e = state.errors ?? {};
  const [summary, setSummary] = useState(() => {
    const s = Object.fromEntries(SALARY_FIELDS.map((k) => [k, v[k] ? rupeesToPaise(v[k]) : 0])) as unknown as SalaryComponents;
    return { gross: grossMonthly(s), wages: codeWages(s), core: s.basic + s.dearnessAllowance };
  });

  function onInput(ev: FormEvent<HTMLFormElement>) {
    const s = readSalary(ev.currentTarget);
    setSummary({ gross: grossMonthly(s), wages: codeWages(s), core: s.basic + s.dearnessAllowance });
  }

  const today = new Date().toISOString().slice(0, 10);

  return (
    <form key={state.n ?? 0} action={formAction} onInput={onInput} className="space-y-8">
      <FormMessage message={state.message} ok={state.ok} />
      {Object.keys(e).length > 0 && <FormMessage message="Please fix the highlighted fields." />}

      <fieldset className="grid grid-cols-1 gap-4 sm:grid-cols-3">
        <legend className="mb-2 text-sm font-semibold text-slate-900">Personal details</legend>
        <Field label="Employee code" name="employeeCode" error={e.employeeCode}>
          <Input name="employeeCode" defaultValue={v.employeeCode} required />
        </Field>
        <Field label="First name" name="firstName" error={e.firstName}>
          <Input name="firstName" defaultValue={v.firstName} required />
        </Field>
        <Field label="Last name" name="lastName" error={e.lastName}>
          <Input name="lastName" defaultValue={v.lastName} required />
        </Field>
        <Field label="Date of birth" name="dateOfBirth" error={e.dateOfBirth}>
          <Input name="dateOfBirth" type="date" max={today} defaultValue={v.dateOfBirth} required />
        </Field>
        <Field label="Gender" name="gender" error={e.gender}>
          <Select name="gender" defaultValue={v.gender ?? ""} required>
            <option value="" disabled>
              Choose…
            </option>
            <option value="MALE">Male</option>
            <option value="FEMALE">Female</option>
            <option value="OTHER">Other</option>
          </Select>
        </Field>
        <Field label="Father's or spouse's name" name="fatherOrSpouseName" error={e.fatherOrSpouseName} hint="Needed for PF and ESI registration">
          <Input name="fatherOrSpouseName" defaultValue={v.fatherOrSpouseName} />
        </Field>
        <Field label="Mobile" name="phone" error={e.phone}>
          <Input name="phone" inputMode="numeric" defaultValue={v.phone} required />
        </Field>
        <Field label="Email" name="email" error={e.email}>
          <Input name="email" type="email" defaultValue={v.email} />
        </Field>
        <Field label="Emergency contact" name="emergencyContact" error={e.emergencyContact}>
          <Input name="emergencyContact" defaultValue={v.emergencyContact} placeholder="Name and number" />
        </Field>
        <Field label="Address line 1" name="addressLine1" error={e.addressLine1} className="sm:col-span-3">
          <Input name="addressLine1" defaultValue={v.addressLine1} required />
        </Field>
        <Field label="Address line 2" name="addressLine2" error={e.addressLine2} className="sm:col-span-3">
          <Input name="addressLine2" defaultValue={v.addressLine2} />
        </Field>
        <Field label="City" name="city" error={e.city}>
          <Input name="city" defaultValue={v.city} required />
        </Field>
        <Field label="State" name="state" error={e.state}>
          <StateSelect name="state" value={v.state} />
        </Field>
        <Field label="PIN code" name="pincode" error={e.pincode}>
          <Input name="pincode" inputMode="numeric" defaultValue={v.pincode} required />
        </Field>
      </fieldset>

      <fieldset className="grid grid-cols-1 gap-4 sm:grid-cols-3">
        <legend className="mb-2 text-sm font-semibold text-slate-900">Job</legend>
        <Field label="Designation" name="designation" error={e.designation}>
          <Input name="designation" defaultValue={v.designation} required />
        </Field>
        <Field label="Department" name="department" error={e.department}>
          <Input name="department" defaultValue={v.department} />
        </Field>
        <Field label="Employment type" name="employmentType" error={e.employmentType} hint="Fixed-term staff qualify for gratuity after 1 year">
          <Select name="employmentType" defaultValue={v.employmentType ?? "PERMANENT"}>
            <option value="PERMANENT">Permanent</option>
            <option value="FIXED_TERM">Fixed-term</option>
          </Select>
        </Field>
        <Field label="Joining date" name="dateOfJoining" error={e.dateOfJoining}>
          <Input name="dateOfJoining" type="date" defaultValue={v.dateOfJoining} required />
        </Field>
        <Field label="Exit date" name="dateOfExit" error={e.dateOfExit} hint="Leave blank while employed">
          <Input name="dateOfExit" type="date" defaultValue={v.dateOfExit} />
        </Field>
        <Field label="Works in state" name="workState" error={e.workState} hint="Decides professional tax">
          <StateSelect name="workState" value={v.workState} />
        </Field>
      </fieldset>

      <fieldset className="grid grid-cols-1 gap-4 sm:grid-cols-3">
        <legend className="mb-2 text-sm font-semibold text-slate-900">Tax and statutory IDs</legend>
        <Field label="PAN" name="pan" error={e.pan} hint="Without PAN, TDS must be at least 20%">
          <Input name="pan" defaultValue={v.pan} className="uppercase" />
        </Field>
        <Field label="Aadhaar (last 4 digits only)" name="aadhaarLast4" error={e.aadhaarLast4} hint="The full number is not stored">
          <Input name="aadhaarLast4" inputMode="numeric" maxLength={4} defaultValue={v.aadhaarLast4} />
        </Field>
        <Field label="UAN (PF)" name="uan" error={e.uan}>
          <Input name="uan" inputMode="numeric" defaultValue={v.uan} />
        </Field>
        <Field label="ESI IP number" name="esiIpNumber" error={e.esiIpNumber}>
          <Input name="esiIpNumber" inputMode="numeric" defaultValue={v.esiIpNumber} />
        </Field>
        <Field label="Income tax regime" name="taxRegime" error={e.taxRegime} hint="The pay-run engine supports the new regime only for now">
          <Select name="taxRegime" defaultValue={v.taxRegime ?? "NEW"}>
            <option value="NEW">New regime (default)</option>
            <option value="OLD">Old regime</option>
          </Select>
        </Field>
        <label className="flex items-center gap-2 self-end pb-2 text-sm text-slate-700">
          <input type="checkbox" name="pfOptedOut" defaultChecked={v.pfOptedOut === "on"} className="h-4 w-4" />
          Excluded from PF (joined above the wage ceiling and never a PF member)
        </label>
      </fieldset>

      <fieldset className="grid grid-cols-1 gap-4 sm:grid-cols-3">
        <legend className="mb-2 text-sm font-semibold text-slate-900">Bank details</legend>
        <Field label="Account holder name" name="bankAccountName" error={e.bankAccountName}>
          <Input name="bankAccountName" defaultValue={v.bankAccountName} />
        </Field>
        <Field label="Account number" name="bankAccountNumber" error={e.bankAccountNumber}>
          <Input name="bankAccountNumber" inputMode="numeric" autoComplete="off" defaultValue={v.bankAccountNumber} />
        </Field>
        <Field label="IFSC" name="bankIfsc" error={e.bankIfsc}>
          <Input name="bankIfsc" defaultValue={v.bankIfsc} className="uppercase" />
        </Field>
        <Field label="Bank name" name="bankName" error={e.bankName}>
          <Input name="bankName" defaultValue={v.bankName} />
        </Field>
      </fieldset>

      <fieldset className="grid grid-cols-1 gap-4 sm:grid-cols-3">
        <legend className="mb-2 text-sm font-semibold text-slate-900">Monthly salary structure (₹)</legend>
        <Field label="Effective from" name="salaryEffectiveFrom" error={e.salaryEffectiveFrom} hint="Blank means from the joining date. A new date keeps the old structure for past months.">
          <Input name="salaryEffectiveFrom" type="date" defaultValue={v.salaryEffectiveFrom} />
        </Field>
        <Field label="Basic" name="basic" error={e.basic}>
          <Input name="basic" inputMode="decimal" defaultValue={v.basic} required />
        </Field>
        <Field label="Dearness allowance (DA)" name="dearnessAllowance" error={e.dearnessAllowance}>
          <Input name="dearnessAllowance" inputMode="decimal" defaultValue={v.dearnessAllowance} />
        </Field>
        <Field label="HRA" name="hra" error={e.hra}>
          <Input name="hra" inputMode="decimal" defaultValue={v.hra} />
        </Field>
        <Field label="Conveyance" name="conveyance" error={e.conveyance}>
          <Input name="conveyance" inputMode="decimal" defaultValue={v.conveyance} />
        </Field>
        <Field label="Special allowance" name="specialAllowance" error={e.specialAllowance}>
          <Input name="specialAllowance" inputMode="decimal" defaultValue={v.specialAllowance} />
        </Field>
        <Field label="Other allowance" name="otherAllowance" error={e.otherAllowance}>
          <Input name="otherAllowance" inputMode="decimal" defaultValue={v.otherAllowance} />
        </Field>
        <label className="flex items-center gap-2 self-end pb-2 text-sm text-slate-700 sm:col-span-2">
          <input type="checkbox" name="restrictPfToCeiling" defaultChecked={state.n ? v.restrictPfToCeiling === "on" : (v.restrictPfToCeiling ?? "on") === "on"} className="h-4 w-4" />
          Calculate PF on wages capped at the statutory ceiling (₹25,000)
        </label>
        <div className="rounded-md bg-slate-50 p-3 text-sm text-slate-700 sm:col-span-3">
          Gross monthly: <strong>{formatINR(summary.gross)}</strong> · Wages for PF and gratuity: <strong>{formatINR(summary.wages)}</strong>
          {summary.wages > summary.core && (
            <span className="mt-1 block text-amber-700">
              Basic + DA is under half of gross, so the labour codes add {formatINR(summary.wages - summary.core)} back to wages.
            </span>
          )}
        </div>
      </fieldset>

      <Button type="submit" disabled={pending}>
        {pending ? "Saving…" : submitLabel}
      </Button>
    </form>
  );
}
