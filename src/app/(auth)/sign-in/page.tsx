import Link from "next/link";
import { connection } from "next/server";
import { db } from "@/lib/db";
import { Card } from "@/components/ui";
import { SignInForm } from "./sign-in-form";

export default async function SignInPage() {
  await connection(); // depends on the database, never prerender
  const hasUsers = (await db.user.count()) > 0;
  return (
    <Card title="Sign in">
      <SignInForm />
      {!hasUsers && (
        <p className="mt-4 text-center text-sm text-slate-600">
          First time here?{" "}
          <Link href="/sign-up" className="font-medium text-indigo-600 hover:underline">
            Create the owner account
          </Link>
        </p>
      )}
    </Card>
  );
}
