// Placeholder product source. In production this resolves a collection/ids from
// the tenant's catalog (or emits a Liquid {% for %} loop for send-time). For the
// editor + preview it returns sample products so the block renders real content.

export interface Product {
  id: string;
  title: string;
  price: string;
  imageUrl: string;
  href: string;
}

const SAMPLE: Product[] = [
  { id: "p1", title: "Matte Lip Kit", price: "₦9,500", imageUrl: "", href: "https://" },
  { id: "p2", title: "Glow Serum", price: "₦14,000", imageUrl: "", href: "https://" },
  { id: "p3", title: "Velvet Blush", price: "₦7,200", imageUrl: "", href: "https://" },
  { id: "p4", title: "Silk Foundation", price: "₦18,000", imageUrl: "", href: "https://" },
];

export interface GetProductsOpts {
  source: "collection" | "ids";
  collectionId?: string;
  productIds?: string; // comma-separated
  limit?: number;
}

export function getProducts(opts: GetProductsOpts): Product[] {
  if (opts.source === "ids" && opts.productIds) {
    const ids = opts.productIds
      .split(",")
      .map((s) => s.trim())
      .filter(Boolean);
    const picked = ids.map((id) => SAMPLE.find((p) => p.id === id)).filter(Boolean) as Product[];
    if (picked.length) return picked;
  }
  return SAMPLE.slice(0, opts.limit ?? 4);
}
