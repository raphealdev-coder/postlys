// Read/write helpers for dot-paths into a block's props. One level of nesting is
// enough for the current schema (e.g. "border.radius", "innerPadding").

// eslint-disable-next-line @typescript-eslint/no-explicit-any
export function getByPath(obj: any, path: string): any {
  return path.split(".").reduce((o, k) => (o == null ? o : o[k]), obj);
}

/** Build a shallow patch suitable for updateBlockProps (merges nested one level). */
// eslint-disable-next-line @typescript-eslint/no-explicit-any
export function buildPatch(props: any, path: string, value: any): Record<string, any> {
  if (!path.includes(".")) return { [path]: value };
  const [head, tail] = path.split(".");
  return { [head]: { ...(props[head] ?? {}), [tail]: value } };
}
