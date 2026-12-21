"use client";

import { useActionState, useMemo } from "react";
import { INDIAN_STATES } from "@/lib/india";
import { counted, type FormState } from "@/lib/validation/form";
import { Button, Field, FormMessage, Input, Select } from "./ui";

type Action = (prev: FormState, formData: FormData) => Promise<FormState>;

export function BusinessForm({
  action,
  initial,
  submitLabel,
}: {
  action: Action;
  initial?: Record<string, string>;
  submitLabel: string;
}) {
  const [state, formAction, pending] = useActionState(useMemo(() => counted(action), [action]), { values: initial });
  const v = state.values ?? {};
  const e = state.errors ?? {};

  return (
    <form key={state.n ?? 0} action={formAction} className="space-y-8">
      <FormMessage message={state.message} ok={state.ok} />

      <fieldset className="grid grid-cols-1 gap-4 sm:grid-cols-2">
        <legend className="mb-2 text-sm font-semibold text-slate-900">About the business</legend>
        <Field label="Business name" name="name" error={e.name}>
          <Input name="name" defaultValue={v.name} required />
        </Field>
        <Field label="Legal name" name="legalName" error={e.legalName} hint="As on PAN">
          <Input name="legalName" defaultValue={v.legalName} required />
        </Field>
        <Field label="Type of business" name="constitution" error={e.constitution}>
          <Select name="constitution" defaultValue={v.constitution ?? ""} required>
            <option value="" disabled>
              Choose…
            </option>
            <option value="PROPRIETORSHIP">Sole proprietorship</option>
            <option value="PARTNERSHIP">Partnership firm</option>
            <option value="LLP">LLP</option>
            <option value="PRIVATE_LIMITED">Private limited company</option>
            <option value="OTHER">Other</option>
          </Select>
        </Field>
        <Field label="Email" name="email" error={e.email}>
          <Input name="email" type="email" defaultValue={v.email} required />
        </Field>
        <Field label="Phone" name="phone" error={e.phone}>
          <Input name="phone" inputMode="numeric" defaultValue={v.phone} required />
        </Field>
      </fieldset>

      <fieldset className="grid grid-cols-1 gap-4 sm:grid-cols-2">
        <legend className="mb-2 text-sm font-semibold text-slate-900">Address</legend>
        <Field label="Address line 1" name="addressLine1" error={e.addressLine1} className="sm:col-span-2">
          <Input name="addressLine1" defaultValue={v.addressLine1} required />
        </Field>
        <Field label="Address line 2" name="addressLine2" error={e.addressLine2} className="sm:col-span-2">
          <Input name="addressLine2" defaultValue={v.addressLine2} />
        </Field>
        <Field label="City" name="city" error={e.city}>
          <Input name="city" defaultValue={v.city} required />
        </Field>
        <Field label="State" name="state" error={e.state}>
          <Select name="state" defaultValue={v.state ?? ""} required>
            <option value="" disabled>
              Choose…
            </option>
            {INDIAN_STATES.map(([code, name]) => (
              <option key={code} value={code}>
                {name}
              </option>
            ))}
          </Select>
        </Field>
        <Field label="PIN code" name="pincode" error={e.pincode}>
          <Input name="pincode" inputMode="numeric" defaultValue={v.pincode} required />
        </Field>
      </fieldset>

      <fieldset className="grid grid-cols-1 gap-4 sm:grid-cols-2">
        <legend className="mb-2 text-sm font-semibold text-slate-900">Tax and statutory registrations</legend>
        <Field label="PAN" name="pan" error={e.pan}>
          <Input name="pan" defaultValue={v.pan} className="uppercase" required />
        </Field>
        <Field label="TAN" name="tan" error={e.tan} hint="Needed to deduct TDS on salary">
          <Input name="tan" defaultValue={v.tan} className="uppercase" />
        </Field>
        <Field label="GSTIN" name="gstin" error={e.gstin}>
          <Input name="gstin" defaultValue={v.gstin} className="uppercase" />
        </Field>
        <Field label="PF establishment code" name="pfEstablishment" error={e.pfEstablishment}>
          <Input name="pfEstablishment" defaultValue={v.pfEstablishment} />
        </Field>
        <Field label="ESI employer code" name="esiEmployerCode" error={e.esiEmployerCode}>
          <Input name="esiEmployerCode" defaultValue={v.esiEmployerCode} />
        </Field>
        <Field label="Professional tax registration" name="ptRegistrationNo" error={e.ptRegistrationNo}>
          <Input name="ptRegistrationNo" defaultValue={v.ptRegistrationNo} />
        </Field>
      </fieldset>

      <Button type="submit" disabled={pending}>
        {pending ? "Saving…" : submitLabel}
      </Button>
    </form>
  );
}
