import { redirect } from "next/navigation";
import { db } from "@/lib/db";
import { requireUser } from "@/lib/server/session";
import { createBusinessAction } from "@/lib/server/business-actions";
import { BusinessForm } from "@/components/business-form";
import { Card, PageHeader } from "@/components/ui";

export default async function OnboardingPage() {
  const user = await requireUser();
  const membership = await db.membership.findFirst({ where: { userId: user.id } });
  if (membership) redirect("/dashboard");

  return (
    <main className="mx-auto max-w-3xl px-4 py-10">
      <PageHeader title="Set up your business" subtitle="These details appear on payslips and statutory reports. You can change them later." />
      <Card>
        <BusinessForm action={createBusinessAction} submitLabel="Save and continue" />
      </Card>
    </main>
  );
}
