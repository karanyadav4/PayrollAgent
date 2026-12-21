import Link from "next/link";
import { notFound } from "next/navigation";
import { requireBusiness } from "@/lib/server/session";
import { getEmployee, structureOn } from "@/lib/server/employees";
import { formatINR } from "@/lib/money";
import { stateName } from "@/lib/india";
import { codeWages, grossMonthly } from "@/lib/payroll/wages";
import { calculateGratuity } from "@/lib/payroll/gratuity";
import { Card, DetailList, PageHeader, secondaryLinkClass } from "@/components/ui";

const date = (d: Date | null) => (d ? d.toLocaleDateString("en-IN", { day: "numeric", month: "short", year: "numeric", timeZone: "UTC" }) : "");
const mask = (s: string | null, keep = 4) => (s ? `${"•".repeat(Math.max(0, s.length - keep))}${s.slice(-keep)}` : "");

export default async function EmployeePage({ params }: PageProps<"/employees/[id]">) {
  const { id } = await params;
  const { business } = await requireBusiness();
  const e = await getEmployee(business.id, id);
  if (!e) notFound();

  const asOf = e.dateOfExit ?? new Date();
  const s = structureOn(e.salaryStructures, asOf) ?? e.salaryStructures[0];
  const wages = s ? codeWages(s) : 0;
  const gratuity = calculateGratuity({
    dateOfJoining: e.dateOfJoining,
    asOf,
    monthlyWages: wages,
    employmentType: e.employmentType,
  });
  const svc = gratuity.service;

  return (
    <>
      <PageHeader
        title={`${e.firstName} ${e.lastName}`}
        subtitle={`${e.employeeCode} · ${e.designation}${e.department ? ` · ${e.department}` : ""}`}
        actions={
          <Link href={`/employees/${e.id}/edit`} className={secondaryLinkClass}>
            Edit
          </Link>
        }
      />
      <div className="grid gap-6 lg:grid-cols-2">
        <Card title="Personal details">
          <DetailList
            items={[
              ["Date of birth", date(e.dateOfBirth)],
              ["Gender", e.gender.charAt(0) + e.gender.slice(1).toLowerCase()],
              ["Father's or spouse's name", e.fatherOrSpouseName],
              ["Mobile", e.phone],
              ["Email", e.email],
              ["Emergency contact", e.emergencyContact],
              ["Address", [e.addressLine1, e.addressLine2, e.city, stateName(e.state), e.pincode].filter(Boolean).join(", ")],
            ]}
          />
        </Card>
        <Card title="Job">
          <DetailList
            items={[
              ["Employment type", e.employmentType === "PERMANENT" ? "Permanent" : "Fixed-term"],
              ["Joining date", date(e.dateOfJoining)],
              ["Exit date", date(e.dateOfExit)],
              ["Status", e.status === "ACTIVE" ? "Active" : "Exited"],
              ["Works in", stateName(e.workState)],
              ["Service", `${svc.years} years, ${svc.months} months`],
            ]}
          />
        </Card>
        <Card title="Tax and statutory IDs">
          <DetailList
            items={[
              ["PAN", e.pan],
              ["Aadhaar", e.aadhaarLast4 ? `XXXX XXXX ${e.aadhaarLast4}` : ""],
              ["UAN", e.uan],
              ["ESI IP number", e.esiIpNumber],
              ["Tax regime", e.taxRegime === "NEW" ? "New" : "Old"],
              ["PF", e.pfOptedOut ? "Excluded" : "Member"],
            ]}
          />
        </Card>
        <Card title="Bank details">
          <DetailList
            items={[
              ["Account holder", e.bankAccountName],
              ["Account number", mask(e.bankAccountNumber)],
              ["IFSC", e.bankIfsc],
              ["Bank", e.bankName],
            ]}
          />
        </Card>
        <Card title="Salary structure">
          {s ? (
            <>
              <DetailList
                items={[
                  ["Effective from", date(s.effectiveFrom)],
                  ["Basic", formatINR(s.basic)],
                  ["Dearness allowance", formatINR(s.dearnessAllowance)],
                  ["HRA", formatINR(s.hra)],
                  ["Conveyance", formatINR(s.conveyance)],
                  ["Special allowance", formatINR(s.specialAllowance)],
                  ["Other allowance", formatINR(s.otherAllowance)],
                  ["Gross monthly", <strong key="g">{formatINR(grossMonthly(s))}</strong>],
                  ["Wages for PF and gratuity", formatINR(wages)],
                ]}
              />
              {e.salaryStructures.length > 1 && (
                <p className="mt-4 text-xs text-slate-500">{e.salaryStructures.length - 1} earlier revision(s) kept for past pay runs.</p>
              )}
            </>
          ) : (
            <p className="text-sm text-slate-600">No salary structure yet.</p>
          )}
        </Card>
        <Card title="Gratuity">
          <DetailList
            items={[
              ["Eligible", gratuity.eligible ? "Yes" : `Not yet (needs ${e.employmentType === "FIXED_TERM" ? "1 year" : "5 years"})`],
              ["Years counted", String(gratuity.countedYears)],
              [e.dateOfExit ? "Payable on exit" : "Payable if they left today", formatINR(gratuity.amount)],
              ["Accrued liability", formatINR(gratuity.accrued)],
            ]}
          />
          <p className="mt-4 text-xs text-slate-500">
            15/26 × last monthly wages × years of service, capped at ₹20 lakh. Based on wages of {formatINR(wages)}.
          </p>
        </Card>
      </div>
    </>
  );
}
