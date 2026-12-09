import { memo } from "react";
import { Image as ImageIcon, ShoppingBag } from "lucide-react";
import type { CSSProperties } from "react";
import type { Block, Spacing } from "../types";
import { getProducts } from "../lib/getProducts";

function padStyle(p: Spacing): CSSProperties {
  return {
    paddingTop: p.top,
    paddingRight: p.right,
    paddingBottom: p.bottom,
    paddingLeft: p.left,
  };
}

/** Read-only visual render of a block from its stored props. This is the canvas
 *  preview, NOT the email HTML serializer — it only has to look right on screen.
 *  Memoized on `block` identity: immer's structural sharing keeps unchanged
 *  blocks referentially stable, so editing one block re-renders only that block
 *  (keeps typing smooth in a 50-block email). */
export const BlockRenderer = memo(function BlockRenderer({ block }: { block: Block }) {
  switch (block.type) {
    case "text": {
      const p = block.props;
      return (
        <div
          style={{
            ...padStyle(p.padding),
            textAlign: p.align,
            color: p.color,
            fontFamily: p.fontFamily,
            fontSize: p.fontSize,
            lineHeight: p.lineHeight,
          }}
          dangerouslySetInnerHTML={{ __html: p.html }}
        />
      );
    }

    case "image": {
      const p = block.props;
      const justify =
        p.align === "left" ? "flex-start" : p.align === "right" ? "flex-end" : "center";
      return (
        <div style={{ ...padStyle(p.padding), display: "flex", justifyContent: justify }}>
          {p.src ? (
            <img
              src={p.src}
              alt={p.alt}
              style={{ width: `${p.width}%`, borderRadius: p.borderRadius, display: "block" }}
            />
          ) : (
            <div
              style={{ width: `${p.width}%`, borderRadius: p.borderRadius }}
              className="grid aspect-[3/2] place-items-center bg-neutral-100 text-neutral-400"
            >
              <ImageIcon size={28} strokeWidth={1.5} />
            </div>
          )}
        </div>
      );
    }

    case "button": {
      const p = block.props;
      const justify =
        p.align === "left" ? "flex-start" : p.align === "right" ? "flex-end" : "center";
      return (
        <div style={{ ...padStyle(p.padding), display: "flex", justifyContent: justify }}>
          <span
            style={{
              background: p.backgroundColor,
              color: p.textColor,
              fontFamily: p.fontFamily,
              fontSize: p.fontSize,
              fontWeight: p.fontWeight,
              borderRadius: p.border.radius,
              borderWidth: p.border.width,
              borderStyle: p.border.style,
              borderColor: p.border.color,
              paddingTop: p.innerPadding.top,
              paddingRight: p.innerPadding.right,
              paddingBottom: p.innerPadding.bottom,
              paddingLeft: p.innerPadding.left,
              width: p.fullWidth ? "100%" : undefined,
              textAlign: "center",
              display: "inline-block",
              cursor: "pointer",
            }}
          >
            {p.text}
          </span>
        </div>
      );
    }

    case "divider": {
      const p = block.props;
      return (
        <div style={padStyle(p.padding)}>
          <div
            style={{
              width: `${p.width}%`,
              marginLeft: "auto",
              marginRight: "auto",
              borderBottomWidth: p.thickness,
              borderBottomStyle: p.style,
              borderBottomColor: p.color,
            }}
          />
        </div>
      );
    }

    case "spacer":
      return <div style={{ height: block.props.height }} />;

    case "social": {
      const p = block.props;
      const justify =
        p.align === "left" ? "flex-start" : p.align === "right" ? "flex-end" : "center";
      return (
        <div
          style={{ ...padStyle(p.padding), display: "flex", justifyContent: justify, gap: p.gap }}
        >
          {p.links.map((l, i) => (
            <span
              key={i}
              title={l.network}
              style={{ width: p.iconSize, height: p.iconSize }}
              className="grid place-items-center rounded-full bg-neutral-800 text-[10px] font-semibold uppercase text-white"
            >
              {l.network.slice(0, 2)}
            </span>
          ))}
        </div>
      );
    }

    case "product": {
      const p = block.props;
      return (
        <div style={padStyle(p.padding)}>
          <div className="mx-auto max-w-[240px] overflow-hidden rounded-xl border border-neutral-200">
            <div className="grid aspect-square place-items-center bg-neutral-100 text-neutral-400">
              {p.imageUrl ? (
                <img src={p.imageUrl} alt={p.title} className="h-full w-full object-cover" />
              ) : (
                <ShoppingBag size={28} strokeWidth={1.5} />
              )}
            </div>
            <div className="p-3 text-center">
              <div className="text-sm font-medium text-neutral-800">{p.title}</div>
              {p.price && <div className="mt-0.5 text-sm text-neutral-500">{p.price}</div>}
              <span className="mt-2 inline-block rounded-md bg-accent px-3 py-1.5 text-xs font-semibold text-white">
                {p.buttonText}
              </span>
            </div>
          </div>
        </div>
      );
    }

    case "productList": {
      const p = block.props;
      const products = getProducts({
        source: p.source,
        collectionId: p.collectionId,
        productIds: p.productIds,
        limit: p.columns * 2,
      });
      return (
        <div style={{ ...padStyle(p.padding), display: "flex", flexWrap: "wrap" }}>
          {products.map((prod) => (
            <div
              key={prod.id}
              style={{ width: `${100 / Math.max(1, p.columns)}%`, padding: 8, textAlign: "center", boxSizing: "border-box" }}
            >
              <div className="grid aspect-square place-items-center rounded-md bg-neutral-100 text-neutral-400">
                {prod.imageUrl ? (
                  <img src={prod.imageUrl} alt={prod.title} className="h-full w-full rounded-md object-cover" />
                ) : (
                  <ShoppingBag size={22} strokeWidth={1.5} />
                )}
              </div>
              <div className="pt-1.5 text-sm font-medium text-neutral-800">{prod.title}</div>
              {p.showPrice && prod.price && <div className="text-xs text-neutral-500">{prod.price}</div>}
              {p.showButton && (
                <span className="mt-1.5 inline-block rounded bg-accent px-2.5 py-1 text-[11px] font-semibold text-white">
                  {p.buttonText}
                </span>
              )}
            </div>
          ))}
        </div>
      );
    }

    case "html": {
      const p = block.props;
      return (
        <div style={padStyle(p.padding)} dangerouslySetInnerHTML={{ __html: p.html }} />
      );
    }

    default: {
      // exhaustiveness guard: adding a block type without a case fails to compile
      const _never: never = block;
      return _never;
    }
  }
});
