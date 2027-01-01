import { build } from "esbuild"

export async function bundleWorker() {
  const bundle = await build({
    entryPoints: ["worker.js"], bundle: true, write: false,
    external: ["cloudflare:workers"], platform: "node", format: "esm", conditions: ["workerd"],
    loader: { ".html": "text", ".css": "text", ".svg": "base64", ".webp": "dataurl" },
  })
  return bundle.outputFiles[0].text
}
