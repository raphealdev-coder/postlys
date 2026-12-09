// Tiptap extension set for the Text block, plus the custom merge-tag node.
//
// The merge tag renders in-editor as a styled pill ("chip") but its text /
// serialized form is the literal {{token}} — so Campaign serialization keeps the
// tokens that Personalization.Apply replaces at send time.

import StarterKit from "@tiptap/starter-kit";
import { Underline } from "@tiptap/extension-underline";
import { Link } from "@tiptap/extension-link";
import { TextAlign } from "@tiptap/extension-text-align";
import { TextStyle, Color, FontSize } from "@tiptap/extension-text-style";
import { Node, mergeAttributes } from "@tiptap/core";

/** Atomic inline node: shows as a chip, serializes to {{token}}. */
export const MergeTag = Node.create({
  name: "mergeTag",
  group: "inline",
  inline: true,
  atom: true,
  selectable: true,

  addAttributes() {
    return { token: { default: "" }, fallback: { default: "" } };
  },
  parseHTML() {
    return [{ tag: "span[data-merge-tag]" }];
  },
  renderHTML({ node, HTMLAttributes }) {
    const token = String(node.attrs.token ?? "");
    const fallback = String(node.attrs.fallback ?? "");
    const label = fallback ? `{{${token}|${fallback}}}` : `{{${token}}}`;
    return [
      "span",
      mergeAttributes(HTMLAttributes, {
        "data-merge-tag": token,
        "data-fallback": fallback,
        class: "merge-chip",
      }),
      label,
    ];
  },
  renderText({ node }) {
    const fb = String(node.attrs.fallback ?? "");
    return fb ? `{{${node.attrs.token}|${fb}}}` : `{{${node.attrs.token}}}`;
  },
});

export function buildExtensions() {
  return [
    // StarterKit bundles link + underline in v3; disable them so our explicitly
    // configured versions are the single source (no duplicate-extension warning).
    StarterKit.configure({
      link: false,
      underline: false,
    }),
    Underline,
    Link.configure({ openOnClick: false, autolink: true }),
    TextAlign.configure({ types: ["heading", "paragraph"] }),
    TextStyle,
    Color,
    FontSize,
    MergeTag,
  ];
}
