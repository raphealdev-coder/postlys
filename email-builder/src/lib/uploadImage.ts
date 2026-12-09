// Placeholder upload. In production this POSTs the file to an asset endpoint
// (e.g. /Campaigns/UploadAsset) and returns the stored URL. For now it returns
// a local object URL so the editor flow works end-to-end without a backend.
export async function uploadImage(file: File): Promise<string> {
  await new Promise((r) => setTimeout(r, 400)); // simulate network
  return URL.createObjectURL(file);
}
