import type { Metadata } from "next";
import "./globals.css";

export const metadata: Metadata = {
  title: "PayrollAgent",
  description: "Payroll and employee records for small businesses in India",
};

export default function RootLayout({ children }: LayoutProps<"/">) {
  return (
    <html lang="en-IN" className="h-full">
      <body className="min-h-full bg-slate-50 text-slate-900 antialiased">{children}</body>
    </html>
  );
}
