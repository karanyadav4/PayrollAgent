import { requireBusiness } from "@/lib/server/session";
import { createEmployeeAction } from "@/lib/server/employee-actions";
import { EmployeeForm } from "@/components/employee-form";
import { Card, PageHeader } from "@/components/ui";

export default async function NewEmployeePage() {
  const { business } = await requireBusiness();
  return (
    <>
      <PageHeader title="Add employee" />
      <Card>
        <EmployeeForm action={createEmployeeAction} initial={{ workState: business.state, state: business.state }} submitLabel="Add employee" />
      </Card>
    </>
  );
}
