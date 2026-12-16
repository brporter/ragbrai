import { defineConfig } from "vitest/config";
import vite from "./vite.config.ts";

export default defineConfig({
  ...vite,
  test: {
    env: { BASE_URL: vite.base! },
    environment: "jsdom",
    coverage: {
      include: ["src/**/*.{ts,tsx}"],
      thresholds: { lines: 100 },
    },
  },
});
