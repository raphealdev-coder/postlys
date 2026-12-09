import { Component, type ErrorInfo, type ReactNode } from "react";
import { AlertTriangle } from "lucide-react";

/** Isolates a single block's render: if it throws, only this block shows a
 *  fallback — the rest of the editor keeps working. */
export class BlockErrorBoundary extends Component<
  { blockType: string; children: ReactNode },
  { failed: boolean; message: string }
> {
  state = { failed: false, message: "" };

  static getDerivedStateFromError(err: unknown) {
    return { failed: true, message: err instanceof Error ? err.message : "Render error" };
  }

  componentDidCatch(err: Error, info: ErrorInfo) {
    // eslint-disable-next-line no-console
    console.error(`Block "${this.props.blockType}" failed to render:`, err, info);
  }

  render() {
    if (this.state.failed) {
      return (
        <div className="m-2 flex items-start gap-2 rounded-lg border border-red-200 bg-red-50 p-3 text-xs text-red-700">
          <AlertTriangle size={15} className="mt-px flex-none" />
          <div>
            <div className="font-semibold">This {this.props.blockType} block couldn&apos;t be displayed.</div>
            <div className="mt-0.5 text-red-500">{this.state.message}</div>
          </div>
        </div>
      );
    }
    return this.props.children;
  }
}
