import Link from "next/link";
import { requireBusiness } from "@/lib/server/session";
import { listEmployees, structureOn } from "@/lib/server/employees";
import { formatINR } from "@/lib/money";
import { codeWages, grossMonthly } from "@/lib/payroll/wages";
import { calculateGratuity } from "@/lib/payroll/gratuity";
import { Card, PageHeader, Stat, linkButtonClass } from "@/components/ui";

export default async function DashboardPage() {
  const { business } = await requireBusiness();
  const employees = await listEmployees(business.id);
  const today = new Date();
  const active = employees.filter((e) => e.status === "ACTIVE");

  let monthlyGross = 0;
  let gratuityLiability = 0;
  const missing: { id: string; name: string; gaps: string[] }[] = [];

  for (const e of active) {
    const s = structureOn(e.salaryStructures, today);
    if (s) {
      monthlyGross += grossMonthly(s);
      gratuityLiability += calculateGratuity({
        dateOfJoining: e.dateOfJoining,
        asOf: today,
        monthlyWages: codeWages(s),
        employmentType: e.employmentType,
      }).accrued;
    }
    const gaps = [
      !s && "salary",
      !e.pan && "PAN",
      !e.bankAccountNumber && "bank account",
      !e.pfOptedOut && !e.uan && "UAN",
    ].filter(Boolean) as string[];
    if (gaps.length) missing.push({ id: e.id, name: `${e.firstName} ${e.lastName}`, gaps });
  }

  const upcomingAnniversaries = active
    .filter((e) => {
      const d = e.dateOfJoining;
      const next = new Date(Date.UTC(today.getUTCFullYear(), d.getUTCMonth(), d.getUTCDate()));
      const diff = (next.getTime() - today.getTime()) / 86_400_000;
      return diff >= 0 && diff <= 30 && next.getUTCFullYear() > d.getUTCFullYear();
    })
    .map((e) => ({ e, years: today.getUTCFullYear() - e.dateOfJoining.getUTCFullYear() }));

  return (
    <>
      <PageHeader title={`Welcome to ${business.name}`} subtitle={today.toLocaleDateString("en-IN", { dateStyle: "full" })} />

      <div className="grid gap-4 sm:grid-cols-3">
        <Stat label="Active employees" value={String(active.length)} note={`${employees.length - active.length} exited`} />
        <Stat label="Monthly gross payroll" value={formatINR(monthlyGross)} note="Before deductions and employer contributions" />
        <Stat label="Gratuity liability" value={formatINR(gratuityLiability)} note="Accrued to date for active staff" />
      </div>

      <div className="mt-6 grid gap-6 lg:grid-cols-2">
        <Card title="Records to complete">
          {active.length === 0 ? (
            <div className="space-y-3 text-sm text-slate-600">
              <p>Add your employees to see payroll totals here.</p>
              <Link href="/employees/new" className={linkButtonClass}>
                Add employee
              </Link>
            </div>
          ) : missing.length === 0 ? (
            <p className="text-sm text-slate-600">Every active employee has salary, PAN, bank and UAN details.</p>
          ) : (
            <ul className="space-y-2 text-sm">
              {missing.map((m) => (
                <li key={m.id}>
                  <Link href={`/employees/${m.id}/edit`} className="font-medium text-indigo-700 hover:underline">
                    {m.name}
                  </Link>{" "}
                  <span className="text-slate-600">is missing {m.gaps.join(", ")}</span>
                </li>
              ))}
            </ul>
          )}
        </Card>
        <Card title="Work anniversaries in the next 30 days">
          {upcomingAnniversaries.length === 0 ? (
            <p className="text-sm text-slate-600">None coming up.</p>
          ) : (
            <ul className="space-y-2 text-sm">
              {upcomingAnniversaries.map(({ e, years }) => (
                <li key={e.id}>
                  {e.firstName} {e.lastName}: {years} year{years === 1 ? "" : "s"}
                  {years === 5 && e.employmentType === "PERMANENT" && <span className="text-amber-700"> (becomes eligible for gratuity)</span>}
                </li>
              ))}
            </ul>
          )}
        </Card>
      </div>
    </>
  );
}
