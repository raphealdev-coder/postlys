// Brand kit: tenant-level defaults applied to new blocks + shown first in color
// pickers. Maps to the existing Postlys Tenant brand columns on the backend
// (BrandPrimary/BrandSecondary/BrandHeadingFont/BrandBodyFont/BrandLogoUrl) plus
// a few button/footer fields (see BACKEND.md).

import type { Block } from "../types";

export interface BrandKit {
  logoUrl: string;
  primary: string;
  secondary: string;
  headingFont: string;
  bodyFont: string;
  buttonBg: string;
  buttonTextColor: string;
  buttonRadius: number;
  footerText: string;
}

export function defaultBrandKit(): BrandKit {
  return {
    logoUrl: "",
    primary: "#ea580c",
    secondary: "#1c1917",
    headingFont: "Helvetica, Arial, sans-serif",
    bodyFont: "Helvetica, Arial, sans-serif",
    buttonBg: "#ea580c",
    buttonTextColor: "#ffffff",
    buttonRadius: 6,
    footerText: "",
  };
}

/** The palette shown first in every color picker: brand colors, de-duplicated. */
export function brandColors(brand: BrandKit): string[] {
  return Array.from(new Set([brand.primary, brand.secondary, brand.buttonBg, brand.buttonTextColor]));
}

/** Apply brand defaults to a freshly-created block (mutates + returns it). */
export function styleBlockWithBrand(block: Block, brand: BrandKit): Block {
  switch (block.type) {
    case "text":
      block.props.fontFamily = brand.bodyFont;
      break;
    case "button":
      block.props.backgroundColor = brand.buttonBg;
      block.props.textColor = brand.buttonTextColor;
      block.props.fontFamily = brand.bodyFont;
      block.props.border = { ...block.props.border, radius: brand.buttonRadius };
      break;
    case "image":
      if (!block.props.src && brand.logoUrl) {
        block.props.src = brand.logoUrl;
        block.props.alt = "Logo";
      }
      break;
    case "divider":
      // keep neutral; nothing brand-specific
      break;
    default:
      break;
  }
  return block;
}
