// Sample values used in previews and test sends, so {{first_name}} shows as a
// real name instead of a raw token. Unknown tokens fall back to a readable
// humanized version of the key.

const SAMPLE: Record<string, string> = {
  first_name: "Alex",
  last_name: "Morgan",
  name: "Alex",
  email: "alex@example.com",
  company: "Acme Co.",
  city: "Lagos",
  coupon: "WELCOME10",
};

function humanize(token: string): string {
  return token.replace(/_/g, " ").replace(/\b\w/g, (c) => c.toUpperCase());
}

/** Replace every {{token}} in a string with its sample value. */
export function applySampleData(input: string): string {
  return input.replace(/\{\{\s*([a-zA-Z0-9_]+)\s*\}\}/g, (_m, token: string) => {
    const key = token.toLowerCase();
    return SAMPLE[key] ?? humanize(token);
  });
}
