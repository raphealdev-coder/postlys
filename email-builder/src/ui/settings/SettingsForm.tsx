import { useEditorStore } from "../../store";
import type { Block } from "../../types";
import { blockSchemas } from "./schema";
import { ControlField, type ChangeOpts } from "./controls";
import { getByPath, buildPatch } from "./paths";
import { VisibilityEditor } from "./VisibilityEditor";
import { ResponsiveEditor } from "./ResponsiveEditor";

/** Renders the settings form for a block entirely from its schema. */
export function SettingsForm({ block }: { block: Block }) {
  const updateBlockProps = useEditorStore((s) => s.updateBlockProps);
  const schema = blockSchemas[block.type];

  return (
    <div className="space-y-5">
      {schema.groups.map((group) => (
        <section key={group.title}>
          <h3 className="mb-2.5 text-[11px] font-semibold uppercase tracking-wide text-neutral-400">
            {group.title}
          </h3>
          <div className="space-y-3">
            {group.controls.map((control) => {
              const value = getByPath(block.props, control.path);
              const onChange = (v: unknown, opts?: ChangeOpts) =>
                updateBlockProps(block.id, buildPatch(block.props, control.path, v), opts);
              return (
                <ControlField
                  key={control.path + control.kind}
                  control={control}
                  value={value}
                  onChange={onChange}
                />
              );
            })}
          </div>
        </section>
      ))}
      {/* every block gets responsive + conditional-visibility settings */}
      <ResponsiveEditor block={block} />
      <VisibilityEditor block={block} />
    </div>
  );
}
