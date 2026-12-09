// =============================================================================
// Personalization helpers — pure functions, unit-tested.
//
// Output targets Liquid (rendered server-side with Fluid in .NET):
//   - merge tag with fallback  ->  {{ first_name | default: "there" }}
//   - visibility rule          ->  {% if segment == "vip" %}...{% endif %}
//
// applyContact() is a small client-side Liquid subset used ONLY for the editor's
// "Preview as contact" — it fills merge tags and evaluates the if-markers so the
// preview matches what a given contact would receive.
// =============================================================================

import type { VisibilityRule } from "../types";

const quote = (s: string) => `"${s.replace(/"/g, "&quot;")}"`;

/** Merge tag -> Liquid output. Fallback becomes a `default:` filter. */
export function mergeTagLiquid(token: string, fallback = ""): string {
  const t = token.trim();
  if (!t) return "";
  return fallback ? `{{ ${t} | default: ${quote(fallback)} }}` : `{{ ${t} }}`;
}

/** Visibility rule -> Liquid {% if %} / {% endif %} markers. */
export function ruleToLiquid(rule: VisibilityRule): { open: string; close: string } {
  const f = rule.field.trim();
  const v = (rule.value ?? "").replace(/"/g, '\\"');
  let cond: string;
  switch (rule.op) {
    case "eq":
      cond = `${f} == "${v}"`;
      break;
    case "neq":
      cond = `${f} != "${v}"`;
      break;
    case "contains":
      cond = `${f} contains "${v}"`;
      break;
    case "isset":
      cond = `${f} != blank`;
      break;
  }
  return { open: `{% if ${cond} %}`, close: `{% endif %}` };
}

/** Human summary of a rule for the UI chip/badge. */
export function ruleSummary(rule: VisibilityRule): string {
  const labels: Record<VisibilityRule["op"], string> = {
    eq: "is",
    neq: "is not",
    contains: "contains",
    isset: "is set",
  };
  return rule.op === "isset"
    ? `${rule.field} is set`
    : `${rule.field} ${labels[rule.op]} "${rule.value}"`;
}

// ---- client-side preview evaluation (Liquid subset) -------------------------

export type Contact = Record<string, string>;

/** Fill merge tags + evaluate {% if %} markers against a contact, for preview. */
export function applyContact(html: string, contact: Contact): string {
  return evalConditionals(fillMergeTags(html, contact), contact);
}

/** Replace {{ token | default: "x" }}, {{ token }}, and legacy {{token}}. */
export function fillMergeTags(html: string, contact: Contact): string {
  return html.replace(
    /\{\{\s*([a-zA-Z0-9_.]+)\s*(?:\|\s*default:\s*"([^"]*)"\s*)?\}\}/g,
    (_m, token: string, fallback: string | undefined) => {
      const val = contact[token.toLowerCase()];
      if (val != null && val !== "") return escapeHtml(val);
      return escapeHtml(fallback ?? "");
    }
  );
}

/** Evaluate non-nested {% if COND %}...{% endif %} blocks against a contact. */
export function evalConditionals(html: string, contact: Contact): string {
  const re = /\{%\s*if\s+([\s\S]+?)\s*%\}([\s\S]*?)\{%\s*endif\s*%\}/g;
  let prev: string;
  let out = html;
  // loop so multiple sibling conditionals all resolve
  do {
    prev = out;
    out = out.replace(re, (_m, cond: string, inner: string) =>
      evalCondition(cond, contact) ? inner : ""
    );
  } while (out !== prev);
  return out;
}

function evalCondition(cond: string, contact: Contact): boolean {
  const notBlank = /^([a-zA-Z0-9_.]+)\s*!=\s*blank$/.exec(cond);
  if (notBlank) {
    const v = contact[notBlank[1].toLowerCase()];
    return v != null && v !== "";
  }
  const m = /^([a-zA-Z0-9_.]+)\s*(==|!=|contains)\s*"([^"]*)"$/.exec(cond);
  if (!m) return true; // unknown condition -> show (fail open in preview)
  const left = (contact[m[1].toLowerCase()] ?? "").toString();
  const op = m[2];
  const right = m[3];
  if (op === "==") return left === right;
  if (op === "!=") return left !== right;
  if (op === "contains") return left.includes(right);
  return true;
}

function escapeHtml(s: string): string {
  return s
    .replace(/&/g, "&amp;")
    .replace(/</g, "&lt;")
    .replace(/>/g, "&gt;");
}

// ---- sample contacts for "Preview as contact" ------------------------------

export interface SampleContact {
  id: string;
  label: string;
  data: Contact;
}

export const sampleContacts: SampleContact[] = [
  {
    id: "vip",
    label: "Alex — VIP",
    data: {
      first_name: "Alex",
      last_name: "Morgan",
      name: "Alex",
      email: "alex@acme.com",
      company: "Acme Co.",
      city: "Lagos",
      segment: "vip",
    },
  },
  {
    id: "new",
    label: "Sam — new (no company)",
    data: {
      first_name: "Sam",
      last_name: "",
      name: "Sam",
      email: "sam@example.com",
      company: "",
      city: "Abuja",
      segment: "new",
    },
  },
];
