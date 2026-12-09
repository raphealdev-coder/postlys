import { useMemo, useState } from "react";
import { Monitor, Smartphone, Moon, Sun, User, AlertTriangle } from "lucide-react";
import { useEditorStore } from "../store";
import { renderEmail } from "../render/renderEmail";
import { applyContact, sampleContacts } from "../render/personalization";
import { Modal } from "./Modal";

type Device = "desktop" | "mobile";

export function PreviewModal({ onClose }: { onClose: () => void }) {
  const doc = useEditorStore((s) => s.doc);
  const [device, setDevice] = useState<Device>("desktop");
  const [dark, setDark] = useState(false);
  const [contactId, setContactId] = useState<string>("");

  // real rendered HTML — not the editor canvas. When a contact is chosen, fill
  // merge tags + evaluate visibility rules so the preview matches their email.
  const html = useMemo(() => {
    const raw = renderEmail(doc, { darkMode: dark });
    const contact = sampleContacts.find((c) => c.id === contactId);
    return contact ? applyContact(raw, contact.data) : raw;
  }, [doc, dark, contactId]);
  const width = device === "mobile" ? 375 : 600;
  const hasImages = useMemo(
    () => doc.sections.some((s) => s.columns.some((c) => c.blocks.some((b) => b.type === "image" && b.props.src))),
    [doc]
  );

  return (
    <Modal title="Preview" wide onClose={onClose}>
      <div className="flex flex-none items-center justify-between border-b border-neutral-200 px-5 py-2">
        <div className="flex items-center rounded-lg bg-neutral-100 p-0.5">
          <Seg active={device === "desktop"} onClick={() => setDevice("desktop")}>
            <Monitor size={15} /> Desktop
          </Seg>
          <Seg active={device === "mobile"} onClick={() => setDevice("mobile")}>
            <Smartphone size={15} /> Mobile
          </Seg>
        </div>
        <div className="flex items-center gap-2">
          <label className="flex items-center gap-1.5 rounded-lg border border-neutral-200 px-2.5 py-1.5 text-xs text-neutral-600">
            <User size={14} className="text-neutral-400" />
            <span className="hidden sm:inline">Preview as</span>
            <select
              value={contactId}
              onChange={(e) => setContactId(e.target.value)}
              className="bg-transparent text-xs font-medium focus:outline-none"
            >
              <option value="">Raw (tags visible)</option>
              {sampleContacts.map((c) => (
                <option key={c.id} value={c.id}>
                  {c.label}
                </option>
              ))}
            </select>
          </label>
          <button
            type="button"
            onClick={() => setDark((v) => !v)}
            className={`flex items-center gap-1.5 rounded-lg border px-3 py-1.5 text-xs font-medium transition ${
              dark
                ? "border-neutral-700 bg-neutral-800 text-white"
                : "border-neutral-200 text-neutral-600 hover:bg-neutral-50"
            }`}
          >
            {dark ? <Moon size={14} /> : <Sun size={14} />}
            {dark ? "Dark" : "Light"}
          </button>
        </div>
      </div>
      {dark && hasImages && (
        <div className="flex flex-none items-start gap-2 border-b border-amber-100 bg-amber-50 px-5 py-2 text-[11px] text-amber-700">
          <AlertTriangle size={13} className="mt-px flex-none" />
          <span>
            Images with transparent backgrounds can look wrong in dark mode (dark icons on a dark
            canvas). Add a dark-mode version on the image, or give logos a solid background.
          </span>
        </div>
      )}
      <div className="flex flex-1 justify-center overflow-auto bg-neutral-100 p-6">
        <iframe
          title="Email preview"
          srcDoc={html}
          style={{
            width,
            height: 640,
            maxWidth: "100%",
            border: "1px solid #e5e7eb",
            borderRadius: 10,
            background: "#fff",
            transition: "width 0.2s",
          }}
        />
      </div>
    </Modal>
  );
}

function Seg({
  children,
  active,
  onClick,
}: {
  children: React.ReactNode;
  active: boolean;
  onClick: () => void;
}) {
  return (
    <button
      type="button"
      onClick={onClick}
      className={`flex items-center gap-1.5 rounded-md px-3 py-1.5 text-xs font-medium transition ${
        active ? "bg-white text-neutral-800 shadow-sm" : "text-neutral-500 hover:text-neutral-700"
      }`}
    >
      {children}
    </button>
  );
}
