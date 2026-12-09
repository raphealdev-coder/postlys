import { processImage } from "./imageProcessing";
import { uploadAsset } from "../api/client";

// Resize + compress (max 1200px, WebP) then persist. Falls back to a local
// object URL when there's no backend (standalone dev), so the editor flow works
// end-to-end either way.
export async function uploadImage(file: File): Promise<string> {
  const processed = await processImage(file, { maxWidth: 1200, format: "webp" });
  const name = file.name.replace(/\.[^.]+$/, "") + ".webp";
  try {
    const dto = await uploadAsset(processed.blob, name, "");
    return dto.url;
  } catch {
    return URL.createObjectURL(processed.blob);
  }
}
