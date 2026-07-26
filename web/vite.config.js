import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";
// Static SPA served at bryanporter.com/ragbrai. `base: "/ragbrai/"` makes all
// asset, data, and photo URLs absolute under that subpath so they resolve
// correctly both in dev (http://localhost:5173/ragbrai/) and behind Caddy's
// `handle_path /ragbrai/*` (which strips the prefix before the container).
export default defineConfig({
    base: "/ragbrai/",
    plugins: [react()],
    server: { port: 5173 },
});
