import "server-only";
import { betterAuth } from "better-auth";
import { APIError } from "better-auth/api";
import { prismaAdapter } from "better-auth/adapters/prisma";
import { nextCookies } from "better-auth/next-js";
import { db } from "@/lib/db";

export const auth = betterAuth({
  database: prismaAdapter(db, { provider: "postgresql" }),
  emailAndPassword: {
    enabled: true,
    minPasswordLength: 10,
  },
  databaseHooks: {
    user: {
      create: {
        // Single-business mode: only the very first person may sign up and
        // becomes the owner. Further users will be invited (not built yet).
        before: async (user) => {
          const existing = await db.user.count();
          if (existing > 0) {
            throw new APIError("FORBIDDEN", {
              message: "Sign-up is closed. Ask the business owner for access.",
            });
          }
          return { data: user };
        },
      },
    },
  },
  // nextCookies must be the last plugin so Server Actions can set cookies.
  plugins: [nextCookies()],
});
