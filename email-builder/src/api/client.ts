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

export async function saveEmail(id: number, data: SaveEmailInput): Promise<SaveResult> {
  const res = await request(`/api/emails/${id}`, {
    method: "PUT",
    body: JSON.stringify({
      name: data.name,
      subject: data.subject,
      preheader: data.preheader,
      designJson: JSON.stringify(data.design),
      html: data.html,
      version: data.version,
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

function safeParse(json: string): EmailDocument {
  try {
    return JSON.parse(json) as EmailDocument;
  } catch {
    return emptyDocument();
  }
}
