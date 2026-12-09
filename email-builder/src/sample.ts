// Seed content for the shell. Built from the real factories and mutated, so the
// canvas renders this out of the store exactly like user-authored content —
// there is no hard-coded JSON literal and no hard-coded JSX anywhere downstream.

import {
  createSection,
  createBlock,
  defaultSettings,
  type EmailDocument,
  type TextBlock,
  type ButtonBlock,
  type ImageBlock,
} from "./types";
import type { MergeTag } from "./store";

export function sampleDocument(): EmailDocument {
  // Hero section: logo image + heading + body
  const hero = createSection([1]);
  const logo = createBlock("image") as ImageBlock;
  logo.props.src = "";
  logo.props.alt = "Logo";
  logo.props.width = 40;
  const heading = createBlock("text") as TextBlock;
  heading.props.html = "<h1 style=\"margin:0;font-size:26px;\">Welcome to Postlys 👋</h1>";
  heading.props.align = "center";
  const intro = createBlock("text") as TextBlock;
  intro.props.html =
    "<p style=\"margin:0;\">Hi {{name}}, thanks for joining. Here's a quick look at what you can do.</p>";
  intro.props.align = "center";
  hero.columns[0].blocks.push(logo, heading, intro);

  // CTA section: button
  const ctaSection = createSection([1]);
  const cta = createBlock("button") as ButtonBlock;
  cta.props.text = "Open your dashboard";
  ctaSection.columns[0].blocks.push(cta);

  // Divider
  const dividerSection = createSection([1]);
  dividerSection.columns[0].blocks.push(createBlock("divider"));

  // Two-column feature row
  const features = createSection([1, 1]);
  const left = createBlock("text") as TextBlock;
  left.props.html = "<p style=\"margin:0;\"><strong>Fast</strong><br/>Send in minutes.</p>";
  const right = createBlock("text") as TextBlock;
  right.props.html = "<p style=\"margin:0;\"><strong>Simple</strong><br/>No code needed.</p>";
  features.columns[0].blocks.push(left);
  features.columns[1].blocks.push(right);

  // Footer: social icons
  const footer = createSection([1]);
  footer.columns[0].blocks.push(createBlock("social"));

  return {
    version: 1,
    settings: defaultSettings(),
    sections: [hero, ctaSection, dividerSection, features, footer],
  };
}

/** Built-in merge tags plus a couple of sample custom fields. In production the
 *  backend injects this list (name/email + the tenant's custom field keys). */
export function defaultMergeTags(): MergeTag[] {
  return [
    { token: "{{first_name}}", label: "First name" },
    { token: "{{last_name}}", label: "Last name" },
    { token: "{{email}}", label: "Email address" },
    { token: "{{company}}", label: "Company" },
  ];
}
