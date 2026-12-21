import "server-only";
import { cache } from "react";
import { headers } from "next/headers";
import { redirect } from "next/navigation";
import { auth } from "@/lib/auth";
import { db } from "@/lib/db";

/** Returns the signed-in user, or sends the visitor to the sign-in page. */
export const requireUser = cache(async () => {
  const session = await auth.api.getSession({ headers: await headers() });
  if (!session) redirect("/sign-in");
  return session.user;
});

/**
 * Returns the signed-in user and the business they belong to. Sends them to
 * onboarding when no business has been set up yet.
 */
export const requireBusiness = cache(async () => {
  const user = await requireUser();
  const membership = await db.membership.findFirst({
    where: { userId: user.id },
    include: { business: true },
    orderBy: { createdAt: "asc" },
  });
  if (!membership) redirect("/onboarding");
  return { user, business: membership.business, role: membership.role };
});
