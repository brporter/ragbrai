import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";
// Static SPA. `base: "./"` keeps asset URLs relative so the built site can be
// hosted from any subpath (GitHub Pages project site, S3 prefix, etc.).
export default defineConfig({
    base: "./",
    plugins: [react()],
    server: { port: 5173 },
});
