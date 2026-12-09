// Sample values for previews and test sends, so {{ first_name | default: "x" }}
// shows a real name and {% if %} blocks resolve. Delegates to the same Liquid
// subset used by "Preview as contact".

import { fillMergeTags, evalConditionals, type Contact } from "./personalization";

const SAMPLE: Contact = {
  first_name: "Alex",
  last_name: "Morgan",
  name: "Alex",
  email: "alex@example.com",
  company: "Acme Co.",
  city: "Lagos",
  segment: "vip",
  coupon: "WELCOME10",
};

/** Fill merge tags + evaluate conditionals with sample contact data. */
export function applySampleData(input: string): string {
  return evalConditionals(fillMergeTags(input, SAMPLE), SAMPLE);
}
