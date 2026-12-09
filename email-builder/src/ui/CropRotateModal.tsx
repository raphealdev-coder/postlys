import { useEffect, useRef, useState } from "react";
import { RotateCw, RotateCcw, Check, X, Crop } from "lucide-react";
import { Modal } from "./Modal";
import { cropRotateImage, loadImageEl, type CropRect } from "../lib/imageProcessing";

type Rotation = 0 | 90 | 180 | 270;
const DISPLAY_MAX = { w: 520, h: 380 };

/** Crop + rotate an image. Draws a rotated preview to a canvas with a draggable
 *  / resizable crop box; Apply re-encodes via cropRotateImage. */
export function CropRotateModal({
  file,
  name,
  onCancel,
  onApply,
}: {
  file: Blob;
  name: string;
  onCancel: () => void;
  onApply: (blob: Blob) => void;
}) {
  const canvasRef = useRef<HTMLCanvasElement>(null);
  const imgRef = useRef<HTMLImageElement | null>(null);
  const [rotation, setRotation] = useState<Rotation>(0);
  const [disp, setDisp] = useState({ w: 0, h: 0 });
  const [box, setBox] = useState({ x: 0, y: 0, w: 0, h: 0 });
  const [busy, setBusy] = useState(false);
  const drag = useRef<{ mode: "move" | "resize"; sx: number; sy: number; ox: number; oy: number; ow: number; oh: number } | null>(null);

  // load image once
  useEffect(() => {
    const url = URL.createObjectURL(file);
    loadImageEl(url).then((img) => {
      imgRef.current = img;
      redraw(0);
    });
    return () => URL.revokeObjectURL(url);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [file]);

  function redraw(rot: Rotation) {
    const img = imgRef.current;
    const canvas = canvasRef.current;
    if (!img || !canvas) return;
    const rotatedW = rot === 90 || rot === 270 ? img.naturalHeight : img.naturalWidth;
    const rotatedH = rot === 90 || rot === 270 ? img.naturalWidth : img.naturalHeight;
    const scale = Math.min(DISPLAY_MAX.w / rotatedW, DISPLAY_MAX.h / rotatedH, 1);
    const w = Math.round(rotatedW * scale);
    const h = Math.round(rotatedH * scale);
    canvas.width = w;
    canvas.height = h;
    const ctx = canvas.getContext("2d")!;
    ctx.clearRect(0, 0, w, h);
    ctx.save();
    ctx.translate(w / 2, h / 2);
    ctx.rotate((rot * Math.PI) / 180);
    const dw = rot === 90 || rot === 270 ? h : w;
    const dh = rot === 90 || rot === 270 ? w : h;
    ctx.drawImage(img, -dw / 2, -dh / 2, dw, dh);
    ctx.restore();
    setDisp({ w, h });
    setBox({ x: 0, y: 0, w, h }); // reset crop to full on rotate
  }

  function rotate(dir: 1 | -1) {
    const next = (((rotation + dir * 90) % 360) + 360) % 360 as Rotation;
    setRotation(next);
    redraw(next);
  }

  function onPointerDown(e: React.PointerEvent, mode: "move" | "resize") {
    e.preventDefault();
    e.stopPropagation();
    (e.target as HTMLElement).setPointerCapture?.(e.pointerId);
    drag.current = { mode, sx: e.clientX, sy: e.clientY, ox: box.x, oy: box.y, ow: box.w, oh: box.h };
  }
  function onPointerMove(e: React.PointerEvent) {
    const d = drag.current;
    if (!d) return;
    const dx = e.clientX - d.sx;
    const dy = e.clientY - d.sy;
    if (d.mode === "move") {
      setBox((b) => ({
        ...b,
        x: Math.max(0, Math.min(d.ox + dx, disp.w - b.w)),
        y: Math.max(0, Math.min(d.oy + dy, disp.h - b.h)),
      }));
    } else {
      setBox((b) => ({
        ...b,
        w: Math.max(20, Math.min(d.ow + dx, disp.w - b.x)),
        h: Math.max(20, Math.min(d.oh + dy, disp.h - b.y)),
      }));
    }
  }
  function onPointerUp() {
    drag.current = null;
  }

  async function apply() {
    setBusy(true);
    try {
      const full = box.x === 0 && box.y === 0 && box.w === disp.w && box.h === disp.h;
      const crop: CropRect | null = full
        ? null
        : { x: box.x / disp.w, y: box.y / disp.h, w: box.w / disp.w, h: box.h / disp.h };
      const out = await cropRotateImage(file, rotation, crop, { maxWidth: 1200, format: "webp" });
      onApply(out.blob);
    } finally {
      setBusy(false);
    }
  }

  return (
    <Modal title={`Edit image — ${name}`} onClose={onCancel}>
      <div className="flex flex-col items-center gap-3 p-5">
        <div
          className="relative select-none bg-neutral-100"
          style={{ width: disp.w || DISPLAY_MAX.w, height: disp.h || 260 }}
          onPointerMove={onPointerMove}
          onPointerUp={onPointerUp}
        >
          <canvas ref={canvasRef} className="block" />
          {/* crop overlay */}
          {disp.w > 0 && (
            <div
              className="absolute cursor-move border-2 border-accent"
              style={{ left: box.x, top: box.y, width: box.w, height: box.h, boxShadow: "0 0 0 9999px rgba(0,0,0,0.35)" }}
              onPointerDown={(e) => onPointerDown(e, "move")}
            >
              <span
                className="absolute -bottom-1.5 -right-1.5 h-3.5 w-3.5 cursor-se-resize rounded-sm border-2 border-white bg-accent"
                onPointerDown={(e) => onPointerDown(e, "resize")}
              />
            </div>
          )}
        </div>

        <div className="flex w-full items-center justify-between">
          <div className="flex items-center gap-1">
            <Tool onClick={() => rotate(-1)} label="Rotate left">
              <RotateCcw size={16} />
            </Tool>
            <Tool onClick={() => rotate(1)} label="Rotate right">
              <RotateCw size={16} />
            </Tool>
            <span className="ml-2 flex items-center gap-1 text-xs text-neutral-400">
              <Crop size={13} /> drag to crop
            </span>
          </div>
          <div className="flex gap-2">
            <button type="button" onClick={onCancel} className="flex items-center gap-1 rounded-lg px-3 py-2 text-sm font-medium text-neutral-600 hover:bg-neutral-100">
              <X size={15} /> Cancel
            </button>
            <button
              type="button"
              onClick={apply}
              disabled={busy}
              className="flex items-center gap-1 rounded-lg bg-accent px-4 py-2 text-sm font-semibold text-white hover:bg-accent-hover disabled:opacity-50"
            >
              <Check size={15} /> {busy ? "Applying…" : "Apply"}
            </button>
          </div>
        </div>
      </div>
    </Modal>
  );
}

function Tool({ children, onClick, label }: { children: React.ReactNode; onClick: () => void; label: string }) {
  return (
    <button type="button" onClick={onClick} title={label} aria-label={label} className="grid h-9 w-9 place-items-center rounded-lg border border-neutral-200 text-neutral-600 hover:bg-neutral-50">
      {children}
    </button>
  );
}
