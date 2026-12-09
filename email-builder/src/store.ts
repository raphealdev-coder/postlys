// =============================================================================
// Editor store (Zustand + immer).
//
// Holds the document, the current selection, the preview device, and an
// undo/redo history. All structural edits go through `commit()`, which is the
// single place history is recorded — so no action can mutate the doc without
// being undoable.
//
// History model: SNAPSHOT-based, not command-based. Email documents are small
// (kilobytes), so storing whole-document snapshots is simpler and bulletproof
// versus hand-writing an inverse for every action. immer gives us structural
// sharing, so untouched subtrees are shared between snapshots rather than
// deep-copied — cheap memory, trivial correctness.
//
// Transient edits: dragging a slider fires dozens of updates. Passing
// { transient: true } coalesces consecutive edits with the same `key` into one
// history entry, so one undo reverts the whole drag, not one pixel of it.
// =============================================================================

import { create } from "zustand";
import { immer } from "zustand/middleware/immer";
import type {
  EmailDocument,
  EmailSettings,
  Section,
  Column,
  BlockType,
  PropsOf,
  Id,
  VisibilityRule,
  MobileOverrides,
} from "./types";
import { createBlock, createSection, emptyDocument, genId } from "./types";
import type { Block } from "./types";
import { locateBlock, locateColumn, locateSection, clampIndex } from "./tree";
import { defaultBrandKit, styleBlockWithBrand, type BrandKit } from "./brand/brandKit";

const HISTORY_LIMIT = 100;
const COALESCE_MS = 500; // rapid edits within this window group into one history step

// ---- public value types -----------------------------------------------------

export type Device = "desktop" | "mobile";

export type Selection =
  | { kind: "none" }
  | { kind: "section"; id: Id }
  | { kind: "column"; id: Id }
  | { kind: "block"; id: Id };

/** A merge tag offered in the insert dropdown. Injected from the backend at
 *  load time (built-ins {{name}}/{{email}} plus the tenant's custom fields). */
export interface MergeTag {
  token: string; // e.g. "{{name}}"
  label: string; // e.g. "First name"
}

/** An uploaded image in the media library. */
export interface Asset {
  id: string;
  name: string;
  url: string;
  folder: string; // "" = unfiled
  width?: number;
  height?: number;
}

/** A reusable block or section saved to the "Saved" tab. */
export interface SavedBlock {
  id: string;
  name: string;
  kind: "block" | "section";
  json: string; // serialized Block (or Section)
}

/** Everything the backend returns for an email, used to hydrate the store. */
export interface HydrateInput {
  id: number;
  name: string;
  subject: string;
  version: number;
  design: EmailDocument;
  preheader?: string;
  mergeTags?: MergeTag[];
  lastEditedBy?: string;
  lastEditedAt?: string;
}

interface Opts {
  transient?: boolean;
}

// ---- state shape ------------------------------------------------------------

interface EditorState {
  doc: EmailDocument;
  selection: Selection;
  device: Device;
  dirty: boolean;
  mergeTags: MergeTag[];

  // email metadata (what we persist alongside the design)
  emailId: number | null;
  version: number;
  name: string;
  subject: string;
  saveStatus: "idle" | "saving" | "saved" | "error";
  saveError: string;

  // collaboration / history
  lastEditedBy: string;
  lastEditedAt: string | null;
  lockedByOther: boolean;
  lockOwnerName: string;
  viewOnly: boolean;

  // reuse
  brandKit: BrandKit;
  savedBlocks: SavedBlock[];

  // assets (media library)
  assets: Asset[];
  assetFolders: string[];

  past: EmailDocument[];
  future: EmailDocument[];
  _coalesceKey: string | null; // last transient key, for history coalescing
  _coalesceAt: number; // timestamp of last commit, for the debounce window

  // lifecycle
  load: (doc: EmailDocument, mergeTags?: MergeTag[]) => void;
  hydrate: (email: HydrateInput) => void;
  markSaved: () => void;
  setName: (v: string) => void;
  setSubject: (v: string) => void;
  setSaveStatus: (status: EditorState["saveStatus"], error?: string) => void;
  markSavedAt: (version: number) => void;
  replaceDocument: (doc: EmailDocument) => void;
  setLastEdited: (by: string, at: string) => void;
  setLock: (heldByOther: boolean, ownerName: string) => void;
  setViewOnly: (v: boolean) => void;

  // reuse
  setBrandKit: (patch: Partial<BrandKit>) => void;
  setSavedBlocks: (items: SavedBlock[]) => void;
  addSavedBlock: (name: string, block: Block) => SavedBlock;
  renameSavedBlock: (id: string, name: string) => void;
  deleteSavedBlock: (id: string) => void;
  insertSavedBlock: (savedId: string, columnId: Id, index?: number) => void;

  // assets
  setAssets: (items: Asset[]) => void;
  addAsset: (asset: Asset) => void;
  renameAsset: (id: string, name: string) => void;
  deleteAsset: (id: string) => void;
  addFolder: (name: string) => void;
  moveAsset: (id: string, folder: string) => void;

  // selection / view
  select: (sel: Selection) => void;
  clearSelection: () => void;
  setDevice: (d: Device) => void;

  // history
  undo: () => void;
  redo: () => void;
  canUndo: () => boolean;
  canRedo: () => boolean;

  // section-level
  addSection: (weights?: number[], index?: number) => void;
  deleteSection: (id: Id) => void;
  moveSection: (id: Id, toIndex: number) => void;
  updateSection: (
    id: Id,
    patch: Partial<Omit<Section, "id" | "columns">>,
    opts?: Opts
  ) => void;

  // column-level
  updateColumn: (
    id: Id,
    patch: Partial<Omit<Column, "id" | "blocks">>,
    opts?: Opts
  ) => void;

  // block-level
  addBlock: (columnId: Id, type: BlockType, index?: number) => void;
  moveBlock: (blockId: Id, toColumnId: Id, toIndex: number) => void;
  duplicateBlock: (blockId: Id) => void;
  deleteBlock: (blockId: Id) => void;
  moveBlockUp: (blockId: Id) => void;
  moveBlockDown: (blockId: Id) => void;
  updateBlockProps: <T extends BlockType>(
    blockId: Id,
    patch: Partial<PropsOf<T>>,
    opts?: Opts
  ) => void;
  setBlockVisibility: (blockId: Id, rule: VisibilityRule | null) => void;
  setBlockResponsive: (blockId: Id, patch: { hideMobile?: boolean; hideDesktop?: boolean }) => void;
  setBlockMobile: (blockId: Id, patch: Partial<MobileOverrides>, opts?: Opts) => void;

  // settings
  updateSettings: (patch: Partial<EmailSettings>, opts?: Opts) => void;
}

// ---- store ------------------------------------------------------------------

export const useEditorStore = create<EditorState>()(
  immer((set, get) => {
    /**
     * The one path that mutates `doc`. Records history (with coalescing),
     * clears the redo stack, marks dirty, then runs the immer recipe.
     */
    function commit(
      key: string,
      recipe: (doc: EmailDocument) => void,
      transient = false
    ) {
      const before = get().doc; // frozen snapshot (immer freezes outputs)
      const now = Date.now();
      set((s) => {
        // Coalesce only transient edits of the same target that land within the
        // debounce window — so a burst of typing / a slider drag is one step,
        // but a pause (or a different edit) starts a new one.
        const coalesce =
          transient &&
          s._coalesceKey === key &&
          now - s._coalesceAt < COALESCE_MS &&
          s.past.length > 0;
        if (!coalesce) {
          s.past.push(before);
          if (s.past.length > HISTORY_LIMIT) s.past.shift();
          s.future = [];
        }
        s._coalesceKey = transient ? key : null;
        s._coalesceAt = now;
        recipe(s.doc);
        s.dirty = true;
      });
    }

    return {
      doc: emptyDocument(),
      selection: { kind: "none" },
      device: "desktop",
      dirty: false,
      mergeTags: [],
      emailId: null,
      version: 0,
      name: "Untitled campaign",
      subject: "",
      saveStatus: "idle",
      saveError: "",
      lastEditedBy: "",
      lastEditedAt: null,
      lockedByOther: false,
      lockOwnerName: "",
      viewOnly: false,
      brandKit: defaultBrandKit(),
      savedBlocks: [],
      assets: [],
      assetFolders: [],
      past: [],
      future: [],
      _coalesceKey: null,
      _coalesceAt: 0,

      // -- lifecycle --
      load: (doc, mergeTags) =>
        set((s) => {
          s.doc = doc;
          s.mergeTags = mergeTags ?? s.mergeTags;
          s.selection = { kind: "none" };
          s.past = [];
          s.future = [];
          s._coalesceKey = null;
          s._coalesceAt = 0;
          s.dirty = false;
        }),

      hydrate: (email) =>
        set((s) => {
          s.doc = email.design;
          if (email.preheader !== undefined) s.doc.settings.preheader = email.preheader;
          s.emailId = email.id;
          s.version = email.version;
          s.name = email.name;
          s.subject = email.subject;
          s.lastEditedBy = email.lastEditedBy ?? "";
          s.lastEditedAt = email.lastEditedAt ?? null;
          if (email.mergeTags) s.mergeTags = email.mergeTags;
          s.selection = { kind: "none" };
          s.past = [];
          s.future = [];
          s._coalesceKey = null;
          s._coalesceAt = 0;
          s.dirty = false;
          s.saveStatus = "idle";
          s.saveError = "";
        }),

      markSaved: () =>
        set((s) => {
          s.dirty = false;
        }),

      setName: (v) =>
        set((s) => {
          s.name = v;
          s.dirty = true;
        }),

      setSubject: (v) =>
        set((s) => {
          s.subject = v;
          s.dirty = true;
        }),

      setSaveStatus: (status, error) =>
        set((s) => {
          s.saveStatus = status;
          s.saveError = error ?? "";
        }),

      markSavedAt: (version) =>
        set((s) => {
          s.version = version;
          s.dirty = false;
          s.saveStatus = "saved";
          s.saveError = "";
          s.lastEditedBy = "You";
          s.lastEditedAt = new Date().toISOString();
        }),

      setLastEdited: (by, at) =>
        set((s) => {
          s.lastEditedBy = by;
          s.lastEditedAt = at;
        }),

      setLock: (heldByOther, ownerName) =>
        set((s) => {
          s.lockedByOther = heldByOther;
          s.lockOwnerName = ownerName;
        }),

      setViewOnly: (v) =>
        set((s) => {
          s.viewOnly = v;
        }),

      replaceDocument: (doc) =>
        commit("replaceDocument", (d) => {
          d.settings = doc.settings;
          d.sections = doc.sections;
          d.version = doc.version;
        }),

      // -- reuse --
      setBrandKit: (patch) =>
        set((s) => {
          Object.assign(s.brandKit, patch);
        }),

      setSavedBlocks: (items) =>
        set((s) => {
          s.savedBlocks = items;
        }),

      addSavedBlock: (name, block) => {
        const item: SavedBlock = {
          id: genId(),
          name: name.trim() || "Saved block",
          kind: "block",
          json: JSON.stringify(block),
        };
        set((s) => {
          s.savedBlocks.unshift(item);
        });
        return item;
      },

      renameSavedBlock: (id, name) =>
        set((s) => {
          const it = s.savedBlocks.find((x) => x.id === id);
          if (it) it.name = name.trim() || it.name;
        }),

      deleteSavedBlock: (id) =>
        set((s) => {
          s.savedBlocks = s.savedBlocks.filter((x) => x.id !== id);
        }),

      insertSavedBlock: (savedId, columnId, index) =>
        commit(`insertSavedBlock:${savedId}`, (doc) => {
          const item = get().savedBlocks.find((x) => x.id === savedId);
          if (!item) return;
          const loc = locateColumn(doc, columnId);
          if (!loc) return;
          const col = doc.sections[loc.si].columns[loc.ci];
          const block = JSON.parse(item.json) as Block;
          block.id = genId(); // fresh id so repeated inserts don't collide
          col.blocks.splice(clampIndex(index, col.blocks.length), 0, block);
        }),

      // -- assets --
      setAssets: (items) =>
        set((s) => {
          s.assets = items;
          s.assetFolders = Array.from(new Set(items.map((a) => a.folder).filter(Boolean)));
        }),
      addAsset: (asset) =>
        set((s) => {
          s.assets.unshift(asset);
          if (asset.folder && !s.assetFolders.includes(asset.folder)) s.assetFolders.push(asset.folder);
        }),
      renameAsset: (id, name) =>
        set((s) => {
          const a = s.assets.find((x) => x.id === id);
          if (a) a.name = name.trim() || a.name;
        }),
      deleteAsset: (id) =>
        set((s) => {
          s.assets = s.assets.filter((x) => x.id !== id);
        }),
      addFolder: (name) =>
        set((s) => {
          const n = name.trim();
          if (n && !s.assetFolders.includes(n)) s.assetFolders.push(n);
        }),
      moveAsset: (id, folder) =>
        set((s) => {
          const a = s.assets.find((x) => x.id === id);
          if (a) a.folder = folder;
        }),

      // -- selection / view --
      select: (sel) =>
        set((s) => {
          s.selection = sel;
        }),
      clearSelection: () =>
        set((s) => {
          s.selection = { kind: "none" };
        }),
      setDevice: (d) =>
        set((s) => {
          s.device = d;
        }),

      // -- history --
      undo: () => {
        const { past, future, doc } = get();
        if (past.length === 0) return;
        set({
          doc: past[past.length - 1],
          past: past.slice(0, -1),
          future: [...future, doc],
          _coalesceKey: null,
          dirty: true,
        });
      },
      redo: () => {
        const { past, future, doc } = get();
        if (future.length === 0) return;
        set({
          doc: future[future.length - 1],
          future: future.slice(0, -1),
          past: [...past, doc],
          _coalesceKey: null,
          dirty: true,
        });
      },
      canUndo: () => get().past.length > 0,
      canRedo: () => get().future.length > 0,

      // -- sections --
      addSection: (weights = [1], index) =>
        commit("addSection", (doc) => {
          const at = clampIndex(index, doc.sections.length);
          doc.sections.splice(at, 0, createSection(weights));
        }),

      deleteSection: (id) =>
        commit(`deleteSection:${id}`, (doc) => {
          const si = locateSection(doc, id);
          if (si !== -1) doc.sections.splice(si, 1);
        }),

      moveSection: (id, toIndex) =>
        commit(`moveSection:${id}`, (doc) => {
          const from = locateSection(doc, id);
          if (from === -1) return;
          const [sec] = doc.sections.splice(from, 1);
          doc.sections.splice(clampIndex(toIndex, doc.sections.length), 0, sec);
        }),

      updateSection: (id, patch, opts) =>
        commit(
          `updateSection:${id}`,
          (doc) => {
            const si = locateSection(doc, id);
            if (si !== -1) Object.assign(doc.sections[si], patch);
          },
          opts?.transient
        ),

      // -- columns --
      updateColumn: (id, patch, opts) =>
        commit(
          `updateColumn:${id}`,
          (doc) => {
            const loc = locateColumn(doc, id);
            if (loc) Object.assign(doc.sections[loc.si].columns[loc.ci], patch);
          },
          opts?.transient
        ),

      // -- blocks --
      addBlock: (columnId, type, index) => {
        const brand = get().brandKit;
        commit("addBlock", (doc) => {
          const loc = locateColumn(doc, columnId);
          if (!loc) return;
          const col = doc.sections[loc.si].columns[loc.ci];
          const block = styleBlockWithBrand(createBlock(type), brand);
          col.blocks.splice(clampIndex(index, col.blocks.length), 0, block);
        });
      },

      moveBlock: (blockId, toColumnId, toIndex) =>
        commit(`moveBlock:${blockId}`, (doc) => {
          const from = locateBlock(doc, blockId);
          const to = locateColumn(doc, toColumnId);
          if (!from || !to) return;
          const [block] = doc.sections[from.si].columns[from.ci].blocks.splice(
            from.bi,
            1
          );
          const dest = doc.sections[to.si].columns[to.ci].blocks;
          dest.splice(clampIndex(toIndex, dest.length), 0, block);
        }),

      duplicateBlock: (blockId) =>
        commit(`duplicateBlock:${blockId}`, (doc) => {
          const loc = locateBlock(doc, blockId);
          if (!loc) return;
          const col = doc.sections[loc.si].columns[loc.ci];
          const src = col.blocks[loc.bi];
          // deep clone + fresh id so the copy is an independent node. JSON clone
          // (not structuredClone) because `src` is an immer draft Proxy here,
          // which structuredClone refuses; blocks are plain JSON-safe data.
          const copy = JSON.parse(JSON.stringify(src));
          copy.id = createBlock(src.type).id;
          col.blocks.splice(loc.bi + 1, 0, copy);
        }),

      deleteBlock: (blockId) =>
        commit(`deleteBlock:${blockId}`, (doc) => {
          const loc = locateBlock(doc, blockId);
          if (loc) doc.sections[loc.si].columns[loc.ci].blocks.splice(loc.bi, 1);
        }),

      moveBlockUp: (blockId) => {
        const doc = get().doc;
        const loc = locateBlock(doc, blockId);
        if (!loc || loc.bi === 0) return;
        const col = doc.sections[loc.si].columns[loc.ci];
        get().moveBlock(blockId, col.id, loc.bi - 1);
      },

      moveBlockDown: (blockId) => {
        const doc = get().doc;
        const loc = locateBlock(doc, blockId);
        if (!loc) return;
        const col = doc.sections[loc.si].columns[loc.ci];
        if (loc.bi >= col.blocks.length - 1) return;
        get().moveBlock(blockId, col.id, loc.bi + 1);
      },

      updateBlockProps: (blockId, patch, opts) =>
        commit(
          `updateBlockProps:${blockId}`,
          (doc) => {
            const loc = locateBlock(doc, blockId);
            if (!loc) return;
            const block = doc.sections[loc.si].columns[loc.ci].blocks[loc.bi];
            Object.assign(block.props, patch);
          },
          opts?.transient
        ),

      setBlockVisibility: (blockId, rule) =>
        commit(`setBlockVisibility:${blockId}`, (doc) => {
          const loc = locateBlock(doc, blockId);
          if (!loc) return;
          const block = doc.sections[loc.si].columns[loc.ci].blocks[loc.bi];
          if (rule) block.visibility = rule;
          else delete block.visibility;
        }),

      setBlockResponsive: (blockId, patch) =>
        commit(`setBlockResponsive:${blockId}`, (doc) => {
          const loc = locateBlock(doc, blockId);
          if (!loc) return;
          const block = doc.sections[loc.si].columns[loc.ci].blocks[loc.bi];
          if (patch.hideMobile !== undefined) block.hideMobile = patch.hideMobile;
          if (patch.hideDesktop !== undefined) block.hideDesktop = patch.hideDesktop;
        }),

      setBlockMobile: (blockId, patch, opts) =>
        commit(
          `setBlockMobile:${blockId}`,
          (doc) => {
            const loc = locateBlock(doc, blockId);
            if (!loc) return;
            const block = doc.sections[loc.si].columns[loc.ci].blocks[loc.bi];
            block.mobile = { ...block.mobile, ...patch };
          },
          opts?.transient
        ),

      // -- settings --
      updateSettings: (patch, opts) =>
        commit(
          "updateSettings",
          (doc) => {
            Object.assign(doc.settings, patch);
          },
          opts?.transient
        ),
    };
  })
);
