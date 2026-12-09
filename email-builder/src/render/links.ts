// UTM link helpers. The editor appends UTM params for preview + the stored HTML;
// the backend rewrites links to the /r/{token} click-tracking redirect at send
// time (see BACKEND.md). The unsubscribe link is never tracked or tagged.

import type { UtmSettings } from "../types";

export function isUntrackable(href: string): boolean {
  if (!href) return true;
  const h = href.trim().toLowerCase();
  return (
    h.startsWith("#") ||
    h.startsWith("mailto:") ||
    h.startsWith("tel:") ||
    h.startsWith("{{") || // merge-tag URL, leave as-is
    /unsub|unsubscribe|\{\{\s*unsubscribe/.test(h)
  );
}

/**
 * Append UTM params to a href.
 * - override "off"  -> no tracking
 * - override "a=b&c=d" -> use that literal query instead of the campaign UTM
 * - otherwise -> campaign UTM (when enabled)
 */
export function appendUtm(href: string, utm: UtmSettings, override = ""): string {
  if (isUntrackable(href)) return href;
  if (override === "off") return href;

  let params: string;
  if (override.trim()) {
    params = override.trim().replace(/^\?/, "");
  } else {
    if (!utm.enabled) return href;
    const parts: string[] = [];
    if (utm.source) parts.push(`utm_source=${encodeURIComponent(utm.source)}`);
    if (utm.medium) parts.push(`utm_medium=${encodeURIComponent(utm.medium)}`);
    if (utm.campaign) parts.push(`utm_campaign=${encodeURIComponent(utm.campaign)}`);
    params = parts.join("&");
  }
  if (!params) return href;
  const sep = href.includes("?") ? "&" : "?";
  return href + sep + params;
}

/** Apply campaign UTM to every <a href> in an HTML fragment (e.g. rich text). */
export function applyUtmToHtml(html: string, utm: UtmSettings): string {
  if (!utm.enabled) return html;
  return html.replace(/href="([^"]*)"/g, (_m, href: string) => `href="${appendUtm(href, utm)}"`);
}

export const disabledUtm: UtmSettings = { enabled: false, source: "", medium: "", campaign: "" };
