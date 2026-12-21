import Link from "next/link";
import { connection } from "next/server";
import { db } from "@/lib/db";
import { Card } from "@/components/ui";
import { SignUpForm } from "./sign-up-form";

export default async function SignUpPage() {
  await connection(); // depends on the database, never prerender
  const hasUsers = (await db.user.count()) > 0;
  if (hasUsers) {
    return (
      <Card title="Sign-up is closed">
        <p className="text-sm text-slate-600">
          This business already has an owner account. Ask the owner for access, or{" "}
          <Link href="/sign-in" className="font-medium text-indigo-600 hover:underline">
            sign in
          </Link>
          .
        </p>
      </Card>
    );
  }
  return (
    <Card title="Create the owner account">
      <p className="mb-4 text-sm text-slate-600">You&apos;ll set up your business profile next.</p>
      <SignUpForm />
    </Card>
  );
}
