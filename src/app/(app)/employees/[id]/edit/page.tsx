import { notFound } from "next/navigation";
import { requireBusiness } from "@/lib/server/session";
import { getEmployee } from "@/lib/server/employees";
import { updateEmployeeAction } from "@/lib/server/employee-actions";
import { employeeToFormValues } from "@/lib/server/employee-form-values";
import { EmployeeForm } from "@/components/employee-form";
import { Card, PageHeader } from "@/components/ui";

export default async function EditEmployeePage({ params }: PageProps<"/employees/[id]/edit">) {
  const { id } = await params;
  const { business } = await requireBusiness();
  const employee = await getEmployee(business.id, id);
  if (!employee) notFound();

  return (
    <>
      <PageHeader title={`Edit ${employee.firstName} ${employee.lastName}`} />
      <Card>
        <EmployeeForm
          action={updateEmployeeAction.bind(null, employee.id)}
          initial={employeeToFormValues(employee, employee.salaryStructures[0])}
          submitLabel="Save changes"
        />
      </Card>
    </>
  );
}
