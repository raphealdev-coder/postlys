import { useState } from "react";
import { Loader2, CheckCircle2, AlertCircle, Send } from "lucide-react";
import { useEditorStore } from "../store";
import { renderEmail } from "../render/renderEmail";
import { Modal } from "./Modal";

type Status = "idle" | "loading" | "success" | "error";
const LS_KEY = "postlys:testEmail";
const EMAIL_RE = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;

export function TestSendModal({ onClose }: { onClose: () => void }) {
  const doc = useEditorStore((s) => s.doc);
  const [toEmail, setToEmail] = useState(() => localStorage.getItem(LS_KEY) ?? "");
  const [subject, setSubject] = useState("");
  const [preheader, setPreheader] = useState(doc.settings.preheader ?? "");
  const [status, setStatus] = useState<Status>("idle");
  const [error, setError] = useState("");

  const emailValid = EMAIL_RE.test(toEmail.trim());

  async function submit(e: React.FormEvent) {
    e.preventDefault();
    if (!emailValid) {
      setError("Enter a valid email address.");
      setStatus("error");
      return;
    }
    setStatus("loading");
    setError("");
    localStorage.setItem(LS_KEY, toEmail.trim());
    try {
      // sample data so {{first_name}} shows as "Alex" in the test
      const html = renderEmail(doc, { sampleData: true });
      const res = await fetch("/api/emails/test", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ subject, preheader, html, toEmail: toEmail.trim() }),
      });
      if (!res.ok) {
        if (res.status === 429) throw new Error("Too many test sends — try again in a minute.");
        const t = await res.text().catch(() => "");
        throw new Error(t || `Send failed (${res.status}).`);
      }
      setStatus("success");
    } catch (err) {
      setError(err instanceof Error ? err.message : "Send failed.");
      setStatus("error");
    }
  }

  if (status === "success") {
    return (
      <Modal title="Send a test" onClose={onClose}>
        <div className="flex flex-col items-center gap-3 px-6 py-10 text-center">
          <CheckCircle2 size={44} className="text-green-500" />
          <p className="text-sm font-medium text-neutral-800">Test sent to {toEmail}</p>
          <p className="text-xs text-neutral-500">Check the inbox (and spam) in a moment.</p>
          <button
            type="button"
            onClick={onClose}
            className="mt-2 rounded-lg bg-neutral-900 px-4 py-2 text-sm font-semibold text-white"
          >
            Done
          </button>
        </div>
      </Modal>
    );
  }

  return (
    <Modal title="Send a test" onClose={onClose}>
      <form onSubmit={submit} className="space-y-4 p-5">
        <Field label="Send to">
          <input
            type="email"
            value={toEmail}
            onChange={(e) => setToEmail(e.target.value)}
            placeholder="you@example.com"
            className={input}
            autoFocus
          />
          {!emailValid && toEmail.length > 0 && (
            <p className="mt-1 text-xs text-red-500">That doesn't look like a valid email.</p>
          )}
        </Field>
        <Field label="Subject">
          <input
            type="text"
            value={subject}
            onChange={(e) => setSubject(e.target.value)}
            placeholder="Your subject line"
            className={input}
          />
        </Field>
        <Field label="Preview text (preheader)">
          <input
            type="text"
            value={preheader}
            onChange={(e) => setPreheader(e.target.value)}
            placeholder="Shown after the subject in the inbox"
            className={input}
          />
        </Field>

        {status === "error" && (
          <div className="flex items-start gap-2 rounded-lg bg-red-50 px-3 py-2 text-xs text-red-600">
            <AlertCircle size={15} className="mt-px flex-none" />
            <span>{error}</span>
          </div>
        )}

        <button
          type="submit"
          disabled={status === "loading" || !emailValid}
          className="flex w-full items-center justify-center gap-2 rounded-lg bg-accent py-2.5 text-sm font-semibold text-white transition hover:bg-accent-hover disabled:cursor-not-allowed disabled:opacity-50"
        >
          {status === "loading" ? (
            <>
              <Loader2 size={16} className="animate-spin" /> Sending…
            </>
          ) : (
            <>
              <Send size={15} /> Send test
            </>
          )}
        </button>
        <p className="text-center text-[11px] text-neutral-400">
          Merge tags are filled with sample data (e.g. {"{{first_name}}"} → Alex).
        </p>
      </form>
    </Modal>
  );
}

const input =
  "w-full rounded-lg border border-neutral-200 px-3 py-2 text-sm text-neutral-800 focus:border-accent focus:outline-none focus:ring-2 focus:ring-accent/20";

function Field({ label, children }: { label: string; children: React.ReactNode }) {
  return (
    <label className="block">
      <span className="mb-1 block text-xs font-medium text-neutral-500">{label}</span>
      {children}
    </label>
  );
}
