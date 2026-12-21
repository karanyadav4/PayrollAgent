import { requireBusiness } from "@/lib/server/session";
import { updateBusinessAction } from "@/lib/server/business-actions";
import { BusinessForm } from "@/components/business-form";
import { Card, PageHeader } from "@/components/ui";

export default async function BusinessSettingsPage() {
  const { business } = await requireBusiness();
  const initial = Object.fromEntries(
    Object.entries(business)
      .filter(([, v]) => typeof v === "string")
      .map(([k, v]) => [k, v as string]),
  );
  return (
    <>
      <PageHeader title="Business profile" />
      <Card>
        <BusinessForm action={updateBusinessAction} initial={initial} submitLabel="Save changes" />
      </Card>
    </>
  );
}
