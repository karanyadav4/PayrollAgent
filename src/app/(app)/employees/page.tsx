import Link from "next/link";
import { requireBusiness } from "@/lib/server/session";
import { listEmployees, structureOn } from "@/lib/server/employees";
import { formatINR } from "@/lib/money";
import { grossMonthly } from "@/lib/payroll/wages";
import { Card, PageHeader, linkButtonClass } from "@/components/ui";

export default async function EmployeesPage() {
  const { business } = await requireBusiness();
  const employees = await listEmployees(business.id);
  const today = new Date();

  return (
    <>
      <PageHeader
        title="Employees"
        subtitle={`${employees.filter((e) => e.status === "ACTIVE").length} active`}
        actions={
          <Link href="/employees/new" className={linkButtonClass}>
            Add employee
          </Link>
        }
      />
      <Card>
        {employees.length === 0 ? (
          <p className="text-sm text-slate-600">No employees yet. Add your first employee to get started.</p>
        ) : (
          <div className="overflow-x-auto">
            <table className="min-w-full text-sm">
              <thead className="text-left text-xs uppercase tracking-wide text-slate-500">
                <tr>
                  <th className="py-2 pr-4">Code</th>
                  <th className="py-2 pr-4">Name</th>
                  <th className="py-2 pr-4">Designation</th>
                  <th className="py-2 pr-4">Joined</th>
                  <th className="py-2 pr-4 text-right">Gross / month</th>
                  <th className="py-2">Status</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-100">
                {employees.map((e) => {
                  const s = structureOn(e.salaryStructures, today) ?? e.salaryStructures[0];
                  return (
                    <tr key={e.id}>
                      <td className="py-2 pr-4 font-mono text-xs">{e.employeeCode}</td>
                      <td className="py-2 pr-4">
                        <Link href={`/employees/${e.id}`} className="font-medium text-indigo-700 hover:underline">
                          {e.firstName} {e.lastName}
                        </Link>
                      </td>
                      <td className="py-2 pr-4">{e.designation}</td>
                      <td className="py-2 pr-4">{e.dateOfJoining.toLocaleDateString("en-IN", { timeZone: "UTC" })}</td>
                      <td className="py-2 pr-4 text-right">{s ? formatINR(grossMonthly(s)) : "—"}</td>
                      <td className="py-2">
                        <span className={`rounded-full px-2 py-0.5 text-xs ${e.status === "ACTIVE" ? "bg-green-50 text-green-700" : "bg-slate-100 text-slate-600"}`}>
                          {e.status === "ACTIVE" ? "Active" : "Exited"}
                        </span>
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        )}
      </Card>
    </>
  );
}
