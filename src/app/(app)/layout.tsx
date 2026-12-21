import Link from "next/link";
import { requireBusiness } from "@/lib/server/session";
import { signOutAction } from "../(auth)/actions";

const nav = [
  { href: "/dashboard", label: "Dashboard" },
  { href: "/employees", label: "Employees" },
  { href: "/payroll", label: "Pay run" },
  { href: "/settings/business", label: "Business profile" },
] as const;

export default async function AppLayout({ children }: LayoutProps<"/">) {
  const { user, business } = await requireBusiness();
  return (
    <div className="min-h-screen">
      <header className="border-b border-slate-200 bg-white">
        <div className="mx-auto flex max-w-6xl flex-wrap items-center justify-between gap-4 px-4 py-3">
          <div className="flex items-center gap-6">
            <Link href="/dashboard" className="font-semibold text-indigo-700">
              PayrollAgent
            </Link>
            <nav className="flex gap-4 text-sm">
              {nav.map((item) => (
                <Link key={item.href} href={item.href} className="text-slate-600 hover:text-slate-900">
                  {item.label}
                </Link>
              ))}
            </nav>
          </div>
          <div className="flex items-center gap-3 text-sm text-slate-600">
            <span>
              {business.name} · {user.name}
            </span>
            <form action={signOutAction}>
              <button type="submit" className="text-indigo-600 hover:underline">
                Sign out
              </button>
            </form>
          </div>
        </div>
      </header>
      <main className="mx-auto max-w-6xl px-4 py-8">{children}</main>
    </div>
  );
}
