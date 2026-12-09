// Client-side image processing: downscale to a max width and re-encode to WebP
// or JPEG before upload. Drawing through a canvas also drops EXIF metadata
// (orientation is applied first), so nothing with location data leaves the
// browser; the backend strips EXIF again as defense-in-depth.

export interface ProcessOptions {
  maxWidth?: number; // default 1200
  format?: "webp" | "jpeg"; // default webp
  quality?: number; // 0..1, default 0.82
}

export interface ProcessedImage {
  blob: Blob;
  width: number;
  height: number;
  type: string;
}

export function loadImageEl(src: string): Promise<HTMLImageElement> {
  return new Promise((resolve, reject) => {
    const img = new Image();
    img.onload = () => resolve(img);
    img.onerror = reject;
    img.src = src;
  });
}

async function fileToImage(file: Blob): Promise<HTMLImageElement> {
  const url = URL.createObjectURL(file);
  try {
    return await loadImageEl(url);
  } finally {
    URL.revokeObjectURL(url);
  }
}

function toBlob(canvas: HTMLCanvasElement, type: string, quality: number): Promise<Blob> {
  return new Promise((resolve, reject) =>
    canvas.toBlob((b) => (b ? resolve(b) : reject(new Error("encode failed"))), type, quality)
  );
}

/** Resize (max width) + re-encode. Returns the processed blob + dimensions. */
export async function processImage(file: Blob, opts: ProcessOptions = {}): Promise<ProcessedImage> {
  const maxWidth = opts.maxWidth ?? 1200;
  const type = opts.format === "jpeg" ? "image/jpeg" : "image/webp";
  const quality = opts.quality ?? 0.82;

  const img = await fileToImage(file);
  const scale = Math.min(1, maxWidth / img.naturalWidth || 1);
  const w = Math.max(1, Math.round(img.naturalWidth * scale));
  const h = Math.max(1, Math.round(img.naturalHeight * scale));

  const canvas = document.createElement("canvas");
  canvas.width = w;
  canvas.height = h;
  const ctx = canvas.getContext("2d")!;
  if (type === "image/jpeg") {
    ctx.fillStyle = "#ffffff"; // JPEG has no alpha — flatten onto white
    ctx.fillRect(0, 0, w, h);
  }
  ctx.drawImage(img, 0, 0, w, h);
  const blob = await toBlob(canvas, type, quality);
  return { blob, width: w, height: h, type };
}

export interface CropRect {
  x: number; // 0..1 relative to natural size
  y: number;
  w: number;
  h: number;
}

/** Apply rotation (0/90/180/270) then an optional crop, re-encode. */
export async function cropRotateImage(
  file: Blob,
  rotation: 0 | 90 | 180 | 270,
  crop: CropRect | null,
  opts: ProcessOptions = {}
): Promise<ProcessedImage> {
  const type = opts.format === "jpeg" ? "image/jpeg" : "image/webp";
  const quality = opts.quality ?? 0.82;
  const img = await fileToImage(file);

  // 1) rotate the full image onto a canvas
  const rotated = document.createElement("canvas");
  const rctx = rotated.getContext("2d")!;
  const nw = img.naturalWidth;
  const nh = img.naturalHeight;
  if (rotation === 90 || rotation === 270) {
    rotated.width = nh;
    rotated.height = nw;
  } else {
    rotated.width = nw;
    rotated.height = nh;
  }
  rctx.save();
  rctx.translate(rotated.width / 2, rotated.height / 2);
  rctx.rotate((rotation * Math.PI) / 180);
  rctx.drawImage(img, -nw / 2, -nh / 2);
  rctx.restore();

  // 2) crop (relative coords on the rotated image)
  let out = rotated;
  if (crop) {
    const cx = Math.round(crop.x * rotated.width);
    const cy = Math.round(crop.y * rotated.height);
    const cw = Math.max(1, Math.round(crop.w * rotated.width));
    const ch = Math.max(1, Math.round(crop.h * rotated.height));
    const cropped = document.createElement("canvas");
    cropped.width = cw;
    cropped.height = ch;
    cropped.getContext("2d")!.drawImage(rotated, cx, cy, cw, ch, 0, 0, cw, ch);
    out = cropped;
  }

  // 3) downscale + encode
  const maxWidth = opts.maxWidth ?? 1200;
  if (out.width > maxWidth) {
    const scale = maxWidth / out.width;
    const scaled = document.createElement("canvas");
    scaled.width = maxWidth;
    scaled.height = Math.round(out.height * scale);
    scaled.getContext("2d")!.drawImage(out, 0, 0, scaled.width, scaled.height);
    out = scaled;
  }
  const blob = await toBlob(out, type, quality);
  return { blob, width: out.width, height: out.height, type };
}

export function formatBytes(n: number): string {
  if (n < 1024) return `${n} B`;
  if (n < 1024 * 1024) return `${(n / 1024).toFixed(0)} KB`;
  return `${(n / 1024 / 1024).toFixed(1)} MB`;
}
