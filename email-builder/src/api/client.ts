// API client for the ASP.NET Core backend. Same-origin, cookie-authenticated.
// Sends the antiforgery token (from a <meta name="af-token"> the Razor page
// renders) on mutating requests.

import type { EmailDocument } from "../types";
import { emptyDocument } from "../types";

export class ApiError extends Error {
  constructor(
    public status: number,
    message: string
  ) {
    super(message);
    this.name = "ApiError";
  }
}
/** 401 — the session/token expired; the app should prompt re-auth. */
export class AuthError extends ApiError {}
/** 409 — another tab/client saved first (optimistic-concurrency conflict). */
export class ConcurrencyError extends ApiError {
  constructor(
    public serverVersion: number | null,
    message: string
  ) {
    super(409, message);
    this.name = "ConcurrencyError";
  }
}

export interface EmailData {
  id: number;
  name: string;
  subject: string;
  preheader: string;
  design: EmailDocument;
  html: string;
  version: number;
  lastEditedBy?: string;
  lastEditedAt?: string;
}

export interface SaveResult {
  version: number;
  updatedAt: string;
}

export interface EmailListItem {
  id: number;
  name: string;
  subject: string;
  updatedAt: string;
}

function afToken(): string {
  return (
    document.querySelector('meta[name="af-token"]')?.getAttribute("content") ?? ""
  );
}

async function request(url: string, init: RequestInit = {}): Promise<Response> {
  const res = await fetch(url, {
    credentials: "same-origin",
    headers: {
      "Content-Type": "application/json",
      Accept: "application/json",
      RequestVerificationToken: afToken(),
      ...(init.headers ?? {}),
    },
    ...init,
  });
  if (res.status === 401) throw new AuthError(401, "Your session has expired. Please sign in again.");
  if (res.status === 409) {
    const body = await res.json().catch(() => null);
    throw new ConcurrencyError(
      body?.serverVersion ?? null,
      "This email was changed somewhere else. Reload to get the latest version."
    );
  }
  if (!res.ok) {
    const text = await res.text().catch(() => "");
    throw new ApiError(res.status, text || `Request failed (${res.status}).`);
  }
  return res;
}

export async function loadEmail(id: number): Promise<EmailData> {
  const res = await request(`/api/emails/${id}`);
  const d = await res.json();
  return {
    id: d.id,
    name: d.name ?? "",
    subject: d.subject ?? "",
    preheader: d.preheader ?? "",
    html: d.html ?? "",
    version: d.version ?? 0,
    design: d.designJson ? safeParse(d.designJson) : emptyDocument(),
    lastEditedBy: d.lastEditedBy ?? d.updatedByName ?? "",
    lastEditedAt: d.lastEditedAt ?? d.updatedAt ?? undefined,
  };
}

export interface SaveEmailInput {
  name: string;
  subject: string;
  preheader: string;
  design: EmailDocument;
  html: string;
  version: number;
}

export async function saveEmail(
  id: number,
  data: SaveEmailInput,
  kind: "manual" | "auto" = "manual"
): Promise<SaveResult> {
  const res = await request(`/api/emails/${id}`, {
    method: "PUT",
    body: JSON.stringify({
      name: data.name,
      subject: data.subject,
      preheader: data.preheader,
      designJson: JSON.stringify(data.design),
      html: data.html,
      version: data.version,
      kind, // manual save always snapshots; auto is throttled server-side
    }),
  });
  return res.json();
}

export async function createEmail(name: string): Promise<EmailData> {
  const res = await request("/api/emails", {
    method: "POST",
    body: JSON.stringify({ name }),
  });
  const d = await res.json();
  return {
    id: d.id,
    name: d.name ?? name,
    subject: d.subject ?? "",
    preheader: d.preheader ?? "",
    html: d.html ?? "",
    version: d.version ?? 1,
    design: d.designJson ? safeParse(d.designJson) : emptyDocument(),
  };
}

export async function listEmails(): Promise<EmailListItem[]> {
  const res = await request("/api/emails");
  return res.json();
}

/**
 * Send a test copy of the current design to one address.
 * Sends the antiforgery token (the raw fetch this replaced omitted it, which made
 * the server throw and return its HTML error page — shown verbatim in the modal).
 * Parses a clean message out of ProblemDetails/plain text and NEVER surfaces an
 * HTML error page.
 */
export async function sendTestEmail(input: {
  subject: string;
  preheader: string;
  html: string;
  toEmail: string;
}): Promise<void> {
  const res = await fetch("/api/emails/test", {
    method: "POST",
    credentials: "same-origin",
    headers: {
      "Content-Type": "application/json",
      Accept: "application/json",
      RequestVerificationToken: afToken(),
    },
    body: JSON.stringify(input),
  });
  if (res.ok) return;
  if (res.status === 429) throw new ApiError(429, "Too many test sends — try again in a minute.");
  if (res.status === 401) throw new AuthError(401, "Your session has expired. Please sign in again.");

  let msg = `Send failed (${res.status}).`;
  const body = await res.text().catch(() => "");
  if (body) {
    try {
      const j = JSON.parse(body);
      msg = j.detail || j.error || j.title || msg;
    } catch {
      // Plain text is fine; an HTML error page is not — keep the clean fallback.
      if (!body.trimStart().startsWith("<")) msg = body;
    }
  }
  throw new ApiError(res.status, msg);
}

function safeParse(json: string): EmailDocument {
  try {
    return JSON.parse(json) as EmailDocument;
  } catch {
    return emptyDocument();
  }
}

// ---- reuse: brand kit, saved blocks, templates -----------------------------

import type { BrandKit } from "../brand/brandKit";

export async function getBrandKit(): Promise<BrandKit> {
  const res = await request("/api/brand-kit");
  return res.json();
}

export async function saveBrandKit(kit: BrandKit): Promise<void> {
  await request("/api/brand-kit", { method: "PUT", body: JSON.stringify(kit) });
}

export interface SavedBlockDto {
  id: number;
  name: string;
  kind: "block" | "section";
  json: string;
}

export async function listSavedBlocks(): Promise<SavedBlockDto[]> {
  const res = await request("/api/saved-blocks");
  return res.json();
}
export async function createSavedBlockApi(name: string, kind: "block" | "section", json: string): Promise<SavedBlockDto> {
  const res = await request("/api/saved-blocks", { method: "POST", body: JSON.stringify({ name, kind, json }) });
  return res.json();
}
export async function renameSavedBlockApi(id: number, name: string): Promise<void> {
  await request(`/api/saved-blocks/${id}`, { method: "PUT", body: JSON.stringify({ name }) });
}
export async function deleteSavedBlockApi(id: number): Promise<void> {
  await request(`/api/saved-blocks/${id}`, { method: "DELETE" });
}

export interface TemplateDto {
  id: number;
  name: string;
  category: string;
  designJson: string;
  html: string;
}

export async function listTemplates(): Promise<TemplateDto[]> {
  const res = await request("/api/templates");
  return res.json();
}
export async function createTemplate(input: {
  name: string;
  category: string;
  designJson: string;
  html: string;
}): Promise<TemplateDto> {
  const res = await request("/api/templates", { method: "POST", body: JSON.stringify(input) });
  return res.json();
}
export async function deleteTemplate(id: number): Promise<void> {
  await request(`/api/templates/${id}`, { method: "DELETE" });
}

// ---- assets (media library) ------------------------------------------------

export interface AssetDto {
  id: number;
  name: string;
  url: string;
  folder: string;
  width?: number;
  height?: number;
}

export async function listAssets(): Promise<AssetDto[]> {
  const res = await request("/api/assets");
  return res.json();
}

/** Multipart upload — don't set Content-Type, the browser adds the boundary. */
export async function uploadAsset(blob: Blob, name: string, folder: string): Promise<AssetDto> {
  const fd = new FormData();
  fd.append("file", blob, name);
  fd.append("name", name);
  fd.append("folder", folder);
  const res = await fetch("/api/assets", {
    method: "POST",
    credentials: "same-origin",
    headers: { RequestVerificationToken: afToken() },
    body: fd,
  });
  if (res.status === 401) throw new AuthError(401, "Your session has expired.");
  if (!res.ok) throw new ApiError(res.status, (await res.text().catch(() => "")) || `Upload failed (${res.status}).`);
  return res.json();
}

export async function renameAssetApi(id: number, name: string): Promise<void> {
  await request(`/api/assets/${id}`, { method: "PUT", body: JSON.stringify({ name }) });
}
export async function deleteAssetApi(id: number): Promise<void> {
  await request(`/api/assets/${id}`, { method: "DELETE" });
}

// ---- version history --------------------------------------------------------

export interface VersionDto {
  id: number;
  createdAt: string;
  authorName: string;
  kind: "manual" | "auto" | "restore";
}

export async function listVersions(emailId: number): Promise<VersionDto[]> {
  const res = await request(`/api/emails/${emailId}/versions`);
  return res.json();
}

export async function getVersion(emailId: number, versionId: number): Promise<{ designJson: string; html: string }> {
  const res = await request(`/api/emails/${emailId}/versions/${versionId}`);
  return res.json();
}

/** Restore a version — the backend writes it as a NEW current version. */
export async function restoreVersion(emailId: number, versionId: number): Promise<SaveResult & { designJson: string }> {
  const res = await request(`/api/emails/${emailId}/versions/${versionId}/restore`, { method: "POST" });
  return res.json();
}

// ---- soft lock --------------------------------------------------------------

export interface LockDto {
  heldBy: string | null; // display name of the current holder, null if free
  isYou: boolean; // true if you hold it
}

/** Acquire (or refresh) the edit lock; pass force to take over from someone. */
export async function acquireLock(emailId: number, force = false): Promise<LockDto> {
  const res = await request(`/api/emails/${emailId}/lock`, {
    method: "POST",
    body: JSON.stringify({ force }),
  });
  return res.json();
}
export async function heartbeatLock(emailId: number): Promise<LockDto> {
  const res = await request(`/api/emails/${emailId}/lock/heartbeat`, { method: "POST" });
  return res.json();
}
export async function releaseLock(emailId: number): Promise<void> {
  // keepalive so it still fires during tab close
  await fetch(`/api/emails/${emailId}/lock`, {
    method: "DELETE",
    credentials: "same-origin",
    headers: { RequestVerificationToken: afToken() },
    keepalive: true,
  }).catch(() => {});
}
