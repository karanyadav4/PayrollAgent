import Link from "next/link";
import { requireBusiness } from "@/lib/server/session";
import { previewPayRun } from "@/lib/server/payroll";
import { formatINR } from "@/lib/money";
import { Button, Card, PageHeader, Stat } from "@/components/ui";

const MONTH_RE = /^(\d{4})-(0[1-9]|1[0-2])$/;

function parseMonth(raw: string | string[] | undefined) {
  const m = typeof raw === "string" ? MONTH_RE.exec(raw) : null;
  if (m) return { year: Number(m[1]), month: Number(m[2]) };
  const now = new Date();
  return { year: now.getFullYear(), month: now.getMonth() + 1 };
}

export default async function PayrollPage({ searchParams }: PageProps<"/payroll">) {
  const { business } = await requireBusiness();
  const sp = await searchParams;
  const { year, month } = parseMonth(sp.month);
  const monthValue = `${year}-${String(month).padStart(2, "0")}`;

  const lop: Record<string, number> = {};
  for (const [k, v] of Object.entries(sp)) {
    if (k.startsWith("lop_") && typeof v === "string" && /^\d{1,2}(\.5)?$/.test(v)) lop[k.slice(4)] = Number(v);
  }

  const run = await previewPayRun(business.id, year, month, lop);
  const label = new Date(Date.UTC(year, month - 1, 1)).toLocaleDateString("en-IN", { month: "long", year: "numeric", timeZone: "UTC" });
  const blockers = run.lines.flatMap((l) => l.payslip.blockers.map((b) => ({ id: l.employee.id, name: `${l.employee.firstName} ${l.employee.lastName}`, text: b })));
  const warnings = run.lines.flatMap((l) => l.payslip.warnings.map((w) => ({ id: l.employee.id, name: `${l.employee.firstName} ${l.employee.lastName}`, text: w })));

  return (
    <>
      <PageHeader title={`Pay run: ${label}`} subtitle="A preview calculated from employee records. Nothing is saved or paid yet." />

      <form className="mb-6 flex items-end gap-3" method="get">
        <label className="text-sm text-slate-700">
          Month
          <input type="month" name="month" defaultValue={monthValue} className="ml-2 rounded-md border border-slate-300 px-2 py-1 text-sm" />
        </label>
        <Button type="submit" variant="secondary">
          Show
        </Button>
      </form>

      <div className="grid gap-4 sm:grid-cols-4">
        <Stat label="Gross pay" value={formatINR(run.totals.gross)} note={`${run.lines.length} employees`} />
        <Stat label="Net pay to employees" value={formatINR(run.totals.netPay)} />
        <Stat label="Employer contributions" value={formatINR(run.totals.employer)} note="PF, EPS, EDLI, admin, ESI" />
        <Stat label="Total cost" value={formatINR(run.totals.employerCost)} />
      </div>

      {blockers.length > 0 && (
        <div className="mt-6 rounded-lg border border-red-200 bg-red-50 p-4 text-sm text-red-800">
          <p className="font-semibold">Fix these before paying</p>
          <ul className="mt-2 list-disc pl-5">
            {blockers.map((b, i) => (
              <li key={i}>
                <Link href={`/employees/${b.id}`} className="underline">
                  {b.name}
                </Link>
                : {b.text}
              </li>
            ))}
          </ul>
        </div>
      )}

      <div className="mt-6">
        <Card title="Employees">
          {run.lines.length === 0 ? (
            <p className="text-sm text-slate-600">No employees with a salary structure were on the books in {label}.</p>
          ) : (
            <form method="get">
              <input type="hidden" name="month" value={monthValue} />
              <div className="overflow-x-auto">
                <table className="min-w-full text-sm">
                  <thead className="text-left text-xs uppercase tracking-wide text-slate-500">
                    <tr>
                      <th className="py-2 pr-3">Employee</th>
                      <th className="py-2 pr-3">LOP days</th>
                      <th className="py-2 pr-3 text-right">Paid days</th>
                      <th className="py-2 pr-3 text-right">Gross</th>
                      <th className="py-2 pr-3 text-right">PF</th>
                      <th className="py-2 pr-3 text-right">ESI</th>
                      <th className="py-2 pr-3 text-right">PT</th>
                      <th className="py-2 pr-3 text-right">TDS</th>
                      <th className="py-2 pr-3 text-right">Net pay</th>
                      <th className="py-2 text-right">Employer cost</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-slate-100">
                    {run.lines.map(({ employee: e, payslip: p, lopDays }) => (
                      <tr key={e.id} className="align-top">
                        <td className="py-2 pr-3">
                          <details>
                            <summary className="cursor-pointer font-medium text-indigo-700">
                              {e.firstName} {e.lastName}
                            </summary>
                            <dl className="mt-2 grid grid-cols-2 gap-x-4 gap-y-1 text-xs text-slate-600">
                              <dt>Basic</dt><dd>{formatINR(p.earnings.basic)}</dd>
                              <dt>DA</dt><dd>{formatINR(p.earnings.dearnessAllowance)}</dd>
                              <dt>HRA</dt><dd>{formatINR(p.earnings.hra)}</dd>
                              <dt>Conveyance</dt><dd>{formatINR(p.earnings.conveyance)}</dd>
                              <dt>Special</dt><dd>{formatINR(p.earnings.specialAllowance)}</dd>
                              <dt>Other</dt><dd>{formatINR(p.earnings.otherAllowance)}</dd>
                              <dt>PF wage</dt><dd>{formatINR(p.pfWage)}</dd>
                              <dt>Employer EPF</dt><dd>{formatINR(p.employer.epf)}</dd>
                              <dt>Employer EPS</dt><dd>{formatINR(p.employer.eps)}</dd>
                              <dt>EDLI + admin</dt><dd>{formatINR(p.employer.edli + p.employer.pfAdmin)}</dd>
                              <dt>Employer ESI</dt><dd>{formatINR(p.employer.esi)}</dd>
                              {p.tds && (
                                <>
                                  <dt>Projected yearly income</dt><dd>{formatINR(p.tds.projectedAnnualGross)}</dd>
                                  <dt>Taxable after ₹75,000</dt><dd>{formatINR(p.tds.taxableIncome)}</dd>
                                  <dt>Tax for the year</dt><dd>{formatINR(p.tds.annualTax)}</dd>
                                </>
                              )}
                            </dl>
                          </details>
                        </td>
                        <td className="py-2 pr-3">
                          <input
                            type="number"
                            name={`lop_${e.id}`}
                            min={0}
                            max={p.daysEmployed}
                            step={0.5}
                            defaultValue={lopDays || ""}
                            aria-label={`Loss-of-pay days for ${e.firstName} ${e.lastName}`}
                            className="w-16 rounded-md border border-slate-300 px-2 py-1"
                          />
                        </td>
                        <td className="py-2 pr-3 text-right">{p.payableDays} / {p.daysInMonth}</td>
                        <td className="py-2 pr-3 text-right">{formatINR(p.gross)}</td>
                        <td className="py-2 pr-3 text-right">{formatINR(p.deductions.pf)}</td>
                        <td className="py-2 pr-3 text-right">{formatINR(p.deductions.esi)}</td>
                        <td className="py-2 pr-3 text-right">{formatINR(p.deductions.professionalTax)}</td>
                        <td className="py-2 pr-3 text-right">{formatINR(p.deductions.tds)}</td>
                        <td className="py-2 pr-3 text-right font-semibold">{formatINR(p.netPay)}</td>
                        <td className="py-2 text-right">{formatINR(p.employerCost)}</td>
                      </tr>
                    ))}
                  </tbody>
                  <tfoot className="border-t border-slate-300 font-semibold">
                    <tr>
                      <td className="py-2 pr-3" colSpan={3}>Total</td>
                      <td className="py-2 pr-3 text-right">{formatINR(run.totals.gross)}</td>
                      <td className="py-2 pr-3 text-right">{formatINR(run.lines.reduce((a, l) => a + l.payslip.deductions.pf, 0))}</td>
                      <td className="py-2 pr-3 text-right">{formatINR(run.lines.reduce((a, l) => a + l.payslip.deductions.esi, 0))}</td>
                      <td className="py-2 pr-3 text-right">{formatINR(run.totals.pt)}</td>
                      <td className="py-2 pr-3 text-right">{formatINR(run.totals.tds)}</td>
                      <td className="py-2 pr-3 text-right">{formatINR(run.totals.netPay)}</td>
                      <td className="py-2 text-right">{formatINR(run.totals.employerCost)}</td>
                    </tr>
                  </tfoot>
                </table>
              </div>
              <div className="mt-4">
                <Button type="submit" variant="secondary">
                  Recalculate with loss-of-pay days
                </Button>
              </div>
            </form>
          )}
        </Card>
      </div>

      {warnings.length > 0 && (
        <div className="mt-6">
          <Card title="Notes">
            <ul className="list-disc space-y-1 pl-5 text-sm text-slate-700">
              {warnings.map((w, i) => (
                <li key={i}>
                  {w.name}: {w.text}
                </li>
              ))}
            </ul>
          </Card>
        </div>
      )}

      <p className="mt-6 text-xs text-slate-500">
        Earlier months of the financial year are assumed paid in full, with no loss-of-pay days, until saved pay runs are added.
        Statutory rates are listed in docs/MVP-SPEC.md and must be confirmed by a CA before paying real salaries.
      </p>
    </>
  );
}
