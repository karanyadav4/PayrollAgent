import type { NextConfig } from "next";

// Cache Components is left off on purpose: every page in this app is
// per-user and per-business, so there is little to prerender, and the
// classic dynamic rendering model keeps the code simpler.
const nextConfig: NextConfig = {
  turbopack: {
    rules: {
      "*.css": {
        loaders: ["@tailwindcss/turbopack"],
        as: "*.css",
      },
    },
  },
};

export default nextConfig;
