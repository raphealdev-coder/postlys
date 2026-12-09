import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";

// The editor is a self-contained widget mounted inside the Razor campaign-editor
// page. We build it to wwwroot with STABLE filenames (no content hash) so the
// .cshtml can reference /js/builder/email-builder.{js,css} without a manifest.
// The Docker image build runs `npm run build` in this folder before `dotnet
// publish`, so the bundle ships inside wwwroot.
export default defineConfig({
  plugins: [react()],
  build: {
    outDir: "../wwwroot/js/builder",
    emptyOutDir: true,
    sourcemap: false, // committed bundle ships without the 3.7 MB map
    rollupOptions: {
      input: "src/main.tsx", // UI entry — added in the next phase
      output: {
        entryFileNames: "email-builder.js",
        chunkFileNames: "email-builder-[name].js",
        assetFileNames: "email-builder.[ext]",
      },
    },
  },
});
