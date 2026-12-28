# JS contract & glue

Reference for `js/src/*.ts` and the DOM contracts between Blazor and JS. Read this before
changing the bundle, the command tokens, or any overlay.

## Module layout

- `index.ts` — bootstrap, `create()`, toolbar dispatch, exports.
- `overlays.ts` — floating toolbar, slash menu, block gutters (the per-block hover rails,
  including the drag grip and "+"), link editor.
- `block-layout.ts` — pure per-block geometry (`listTopLevelBlocks` / `computeBlockAnchor`,
  `keyForBlockElement`, `GUTTER_GAP`). One owner for "what are the blocks" and "where does
  something anchored to a block go", shared by `overlays.ts` (the built-in gutter) and the
  extension-facing `ctx.blockLayout` (index.ts). No hover/rail/DOM-event concepts.
- `mentions.ts` — mention nodes, typeahead, freeform highlight. Static in core (~4 kb
  gzipped), activated when configs exist.
- `toc.ts` — heading outline: slugs, DOM-only anchor stamping, optional `<ol>` renderer,
  scrollspy. Static in core (needs only `lexical` + `@lexical/rich-text`).
- `marks.ts` — the `@lexical/mark` MarkNode plus wrap/remove/query/decorate. Static in
  core (+1.5 kb gzipped measured, package included) — the mentions precedent, not the
  table one.
- `comments.ts` — the floating comment composer (`<LexicalCommentComposer>`). Static in
  core; contributes no node — it wraps into `marks.ts`'s MarkNode, so it *requires* a
  sibling marks extension. An extension that also owns a floating overlay: its
  `register(ctx)` drives `[data-lexical-comment-composer]` from `ctx.root` (positioning,
  the CSS Custom Highlight compose-decoration, the `[data-lexical-comment-compose]` add
  button), while `invoke('open')` and the `submit`/`cancel`/`compose` notifies ride the
  extension channel — not a create()-scanned overlay like the link editor.
- `suggestions.ts` — inline suggested-edit diff (`<LexicalSuggestions>`): the
  `SuggestionDeletionNode`/`SuggestionInsertionNode` (both `TextNode` subclasses) plus
  show/remove/clear. Static in core; default-exports the extension factory (`builtIn:
  'suggestions'`). Resolves its target with `text-quote.ts` and `dom-selection.ts`.
- `text-quote.ts` — the shared TextQuoteSelector anchor engine: `flatten` the editor to
  matchable text, `resolve` a `Quote` to the best-scoring DOM `Range` (prefix/suffix
  disambiguate, never gate). One owner for the matching `marks` (`wrapQuote`), `highlights`,
  and `suggestions` all run on. No Lexical imports beyond types.
- `dom-selection.ts` — the read-only selection bridge (invariant #8):
  `$rangeSelectionFromDom` (from the live `window.getSelection()`) and
  `$selectionFromDomRange` (from an arbitrary DOM `Range`), both over Lexical's own
  `$createRangeSelectionFromDom`. Used by `comments`, `marks` and `suggestions`.
- `stats.ts` — word/character/paragraph counts and reading time. Static in core.
- `table.ts` — table node runtime, in-cell action menu, insert grid picker. Lazy chunk.
- `markdown.ts` — lazily `import()`ed `@lexical/markdown`, keeping it and
  `@lexical/code-core` out of core. Adds a mention transformer for configs with a
  `markdownUrlPrefix`; it imports from `mentions.ts` (core), never the reverse.
- `hr.ts` — horizontal rule. Static in core (~1 kb). Ports upstream's `HorizontalRuleNode`
  and adds a non-signal selection painter; see `architecture.md` for why it is a port.
- `page-break.ts` — page break. Static in core (~1 kb). Ports the Lexical playground's
  `PageBreakNode` (`"page-break"`, `figure[type=page-break]`).
- `atomic-block.ts` — `registerAtomicBlockSelection`: the shared click-select,
  Delete/Backspace and selected-class painting for atomic block decorators. Used by
  `hr.ts` and `page-break.ts`; not a factory. Surfaced to extensions as
  `setup.primitives.atomicBlock.register`.
- `indent.ts` — the shared per-editor indent policy (`registerIndentPolicy`): one pair of
  CRITICAL `INDENT_CONTENT_COMMAND`/`OUTDENT_CONTENT_COMMAND` handlers applying the cap,
  the list-item exclusion and opted-in block decorators; default-exports the `indent`
  factory, which also paints the `indent:` controls' disabled state. Static in core.
- `toolbar-dom.ts` — `setElDisabled`, shared by `index.ts` and `indent.ts`.
- `tabindent.ts` — Tab/Shift+Tab block indentation. Static in core, behaviour only (no
  node, no theme). Also a port of upstream's `registerTabIndentation`; its cap is a
  fallback policy in `indent.ts`'s registry rather than a handler of its own.
- `ghost.ts` — inline ghost completion: the muted "rest of the word" hint painted in an
  overlay outside the contenteditable. Static in core (a few hundred bytes, only `lexical`
  types). Surfaced to extensions as `setup.primitives.ghost` (not a `builtIn` factory — it
  is a primitive, not a feature).
- `entity-commit.ts` — the DOM-free, editor-free `buffer → resolve → commit →
  create-if-missing` state machine behind a typed reference field. Static in core (types
  only). Surfaced as `setup.primitives.entityCommit`.
- `extension.ts` — the consumer extension contract. **Types only**, imported with
  `import type` so it never lands in the bundle.
- `tags.ts` — shared update tags, its own module so producers and consumers of a tag never
  import each other (a cycle that would drag the core entry into any lazy chunk).

`mentions.ts`, `table.ts`, `toc.ts`, `marks.ts`, `comments.ts`, `highlights.ts`,
`suggestions.ts`, `stats.ts`, `hr.ts`, `page-break.ts`, `tabindent.ts` and `indent.ts` all
**default-export a `LexicalExtensionFactory`**, so `create()` loads them through the same
contract as a consumer extension — resolved by the closed `builtIn` switch (`'table' |
'mentions' | 'toc' | 'marks' | 'comments' | 'highlights' | 'suggestions' | 'stats' | 'hr' |
'pageBreak' | 'tabIndent' | 'indent'`).

## Bundling

esbuild bundles `index.ts` with `--splitting` into `wwwroot/blazor-lexical.mjs` (the entry
Blazor imports), shared-core chunks, and `table`/`markdown` chunks — all named
`blazor-lexical*.mjs`. Because chunk hashes change with sources, the `.csproj` keeps them
out of the evaluation-time content glob and `RegisterLexicalBundle` adds whatever exists
post-build as static web assets; `build-js.ps1` deletes stale `blazor-lexical*.mjs` before
each run.

`build-js.ps1` also copies `extension.ts` verbatim to
`wwwroot/blazor-lexical-extension.d.ts` (a shipped static web asset) so extension authors
get the contract typed; the `.csproj` registers it alongside the generated `.mjs` files.
That `.d.ts` is the whole asserted extension surface — `setup` (`lexical`/`utils`/
`invokeDotNet`/…, and `setup.primitives` — the ghost/entity-commit/atomic-block
primitives) and the
`register(ctx)` context, `ctx.blockLayout` included (see [extensions.md](extensions.md)) —
so a new `setup`/context member is live the moment it lands here. Adding
`setup.primitives.*` is therefore purely: add the type to `extension.ts`, wire the runtime
factory into the `primitives` object in `index.ts`, and rebuild.

Only `index.ts`'s exports are the Blazor↔JS contract, asserted by
`../../Tests/Integration/ModuleContractTests.cs` — update it when adding or removing
exports (the `table.ts` chunk's exports are internal, reached only via the dynamic import).
Type-check before shipping bundle changes: `npm run typecheck --prefix js`.

## The `data-lexical-command` contract

Buttons declare a token; JS (`runCommandToken` / `updateToolbarDom` / `isCommandActive` in
`index.ts`) interprets it. Keep C# and JS in lockstep.

- `format:{bold|italic|underline|strikethrough|code|subscript|superscript|lowercase|uppercase}`
- `block:{paragraph|h1..h6|quote}` and `block:select` (the `<select>`; option values are
  bare selection tokens, so it also carries `bullet`/`number` inline — the change handler
  routes those through `list:`)
- `list:{bullet|number|remove}` (bullet/number toggle off when already active)
- `history:{undo|redo}` (JS sets `data-lexical-disabled` from can-undo/redo)
- `align:{left|center|right|justify}` (empty clears)
- `link:{toggle|remove}` — `toggle` unwraps when the selection sits in a link, otherwise
  inserts a placeholder `https://` link and dispatches `OPEN_LINK_EDITOR_COMMAND` so the
  floating editor opens on it. There is no URL-input token; the URL is typed in the
  `[data-lexical-link-editor]` popup.
- `table:insert[:RxC]` — default 3×3 with header row; `table:3x4` sets size. Used by the
  slash menu; the toolbar grid picker inserts directly, not via this token. No active state.
- `hr:insert` — dispatches `INSERT_HORIZONTAL_RULE_COMMAND`. Needs no module handle (unlike
  `table:`): without `<LexicalHorizontalRule>` nothing has registered a handler, so the
  token is a silent no-op. No active state.
- `page-break:insert` — dispatches `INSERT_PAGE_BREAK_COMMAND`. Same shape as `hr:insert`:
  without `<LexicalPageBreak>` it is a silent no-op. No active state.
- `clear-formatting`
- `mention:<initiator>` — `startMention` through the mentions runtime; a no-op without one.
  JS sets `data-lexical-disabled` whenever `canStartMention` is false (read-only, no provider
  config for the initiator, or a node/table selection), refreshed on update and on
  editability change. The initiator may contain `:` — every token splits at its first `:`.
- `indent:{in|out}` — dispatches `INDENT_CONTENT_COMMAND`/`OUTDENT_CONTENT_COMMAND`. No
  active state. With `<LexicalIndent>` its CRITICAL handlers cap and filter them, and it
  sets `data-lexical-disabled` (value = the reason) plus `aria-disabled`, and swaps
  `title`/`aria-label` for the reason (originals stashed in `data-lexical-title`/
  `data-lexical-aria-label`, restored on re-enable and dispose). Refreshed synchronously
  on update and editability change; read-only counts as not indentable. With only
  `<LexicalTabIndent>` its fallback cap applies and nothing is painted; with neither, the
  stock rich-text handlers run, uncapped.

Style via `[data-lexical-active]` / `[data-lexical-disabled]` in
`wwwroot/blazor-lexical.css` — never a Blazor-set `.is-active` class. A disabled toolbar
button keeps pointer events (so its `title` tooltip shows); the delegated click listener is
what ignores `[data-lexical-disabled]` controls.

## Overlays

Blazor authors the markup as `ChildContent`; `overlays.ts` only positions and drives it.
Each overlay **activates by marker presence** — `create()` scans the root once and wires
behavior only if the marker exists. Overlay buttons are ordinary `data-lexical-command`
markup, so the overlays add **no interop of their own** — with the single, still-opt-in
exception of the block gutter's hover push (below).

- `data-lexical-floating-toolbar` — shown above a non-empty selection.
- `data-lexical-slash-menu` — typeahead opened by `/`; items carry
  `data-lexical-slash-item` + `data-lexical-slash-keywords`; JS sets
  `data-lexical-slash-active` and deletes the `/query` text before the command runs. An
  item without a `data-lexical-command` (a C# `OnSelect`) is the only slash interop.
- `data-lexical-block-gutter` — a per-block hover **rail**. `registerBlockGutters` scans
  with `querySelectorAll` and drives **all** of them from one registration: one
  `trackHoveredBlock` hit-test, one `data-lexical-drop-line`, one delegated drag/click
  pair on the root. Each rail floats beside the hovered block on the side named by
  `data-lexical-block-gutter-position` (`left-inside` | `left-outside` | `right-inside` |
  `right-outside`, default `right-inside`). `*-inside` anchors to the text column — the
  content box inset by its own padding — and is clamped to the card; `*-outside` anchors
  to the card edge and hangs into the page. Rails sharing a position stack outward in DOM
  order, measured from `getBoundingClientRect().width` (which is why they hide with
  `visibility`, not `display`). Each carries
  `data-lexical-visible` plus `data-lexical-block-key` / `data-lexical-block-index` /
  `data-lexical-block-type`. Rails stay visible for a short **grace window** after the pointer leaves the editor
  (cancelled when it arrives on a rail), which is what makes their buttons reachable at
  all: the gutter gap — and the whole page, for an `outside` rail — is not part of the
  root, so travelling to a rail fires the root's `mouseleave`. Hiding on that event
  directly makes a rail vanish mid-journey.

  Rail **items** are just markup, delegated from the root so they work in whichever rail
  they sit in: `data-lexical-drag-grip` (`draggable`, `<LexicalDragHandle>`) reorders via
  node moves, `data-lexical-add-block` (`<LexicalAddBlockButton>`) inserts a paragraph +
  `/`. Anything else is the host's own `@onclick` markup (invariant 4) — typically
  `<LexicalGutterButton>`, which shares the `blazor-lexical__gutter-item` shape.
- `data-lexical-link-editor` — shows `[data-lexical-link-view]` (preview anchor +
  `[data-lexical-link-edit]` + a `link:remove` button) while the caret is in a link, and
  `[data-lexical-link-edit-form]` (`[data-lexical-link-input]` + cancel/confirm) when
  editing. JS swaps rows via `[hidden]` and updates the URL in place (empty unwraps).
  Confirm/cancel/edit are handled locally, *not* as `data-lexical-command`; only `remove`
  rides the delegated dispatch.
- `data-lexical-table-menu` — in-cell action menu (`registerTableActionMenu` in
  `table.ts`). Floats `[data-lexical-table-trigger]` in the caret cell; the trigger toggles
  `[data-lexical-table-dropdown]`, whose buttons carry
  `data-lexical-table-action="{row-above|row-below|col-left|col-right|row-delete|col-delete|table-delete|row-header|col-header}"`
  and are handled locally against the current cell selection (kept alive by the popup's
  `mousedown` preventDefault).

`<LexicalTableButton>` carries `data-lexical-table-picker` (`registerTablePicker`). It
lives in the toolbar, not the editable surface, but is still scanned from the root at
`create()`; its popover is CSS-anchored and grid cells carry
`data-lexical-table-grid-cell` + `data-row`/`data-col`.

Overlays must be present at `create()` time; conditionally-added overlays aren't rescanned
in v1.

**Positioning.** An overlay placed absolutely relative to the editor root is clipped by any
ancestor with `overflow` set (a scrolling pane, a card with `overflow: hidden`). So the
*floating* overlays — the floating toolbar, slash menu, link editor, comment composer and
mention picker — are `popover="manual"` elements (top layer, so no ancestor clips them)
placed in viewport coordinates, via `floating.ts`: `makeFloating`, `showFloating` /
`hideFloating` (popover plus `data-lexical-visible`), `trackViewport` (capture-phase
`scroll` + `resize`, since fixed placement doesn't move with the page), `caretRect`,
`isAnchorVisible` (a hit test), and `placeFixedNear` (below the anchor, flipped above when
there is more room there, height capped to the room, left edge clamped). The toolbar and
composer keep their own placement (clamped to the text column). They stay DOM children of
the root, so root-delegated listeners and root-scoped selectors still apply.

When the anchor is hidden (scrolled out or clipped), an overlay that captures keys (slash
menu, mention picker) dismisses its trigger; the toolbar hides; the link editor and
composer only go invisible, so an edit in progress survives scrolling away and back.
Overlays anchored to blocks or text stay root-relative on purpose, since being clipped
with their content is correct: block gutters, the drop line, the ghost completion, and
the in-cell table menu (whose dropdown is nested inside its trigger).

## Push channels

`notify` carries one flag per JS→.NET channel, each derived from a `.HasDelegate` on the
C# side and mirrored in `setNotifications` so it can be armed after `create()`:

| Flag | `[JSInvokable]` | Armed by |
|---|---|---|
| `content` | `OnContentChangedInternal`, `OnContentChangedStreamInternal`, `OnContentTooLargeInternal` | `LexicalEditor.OnContentChanged` |
| `selection` | `OnSelectionChangedInternal` | `LexicalEditor.OnSelectionChanged` |
| `blockHover` | `OnBlockHoveredInternal` | `LexicalBlockGutter.OnBlockHovered`, or any `LexicalGutterButton` in a rail |

`content` makes one call per push, chosen by size: inline up to `INLINE_CONTENT_BYTES`, as a
stream above it, and as a bare signal over `notify.maxContentBytes`. All three take `seq`
first, which .NET uses to drop a push that a newer one overtook. See `architecture.md`,
"Document-sized payloads are streamed".

`selection` carries the selected text (`text`, `''` while collapsed) alongside the format
flags, so an app-side action — the "comment on this" button in a floating toolbar — has the
quote it acts on without a follow-up call, and without needing the selection to survive its
own click. `readSelectionState` skips the read while the selection is collapsed, which is
the typing case: it runs on every update.

`blockHover` is the only overlay-owned channel. It is deduped by node key — one crossing
per *block*, not per mousemove — and carries the whole `LexicalBlockRef`, so a subscriber
never needs a follow-up call. There is **one** crossing regardless of how many rails the
editor has: the editor fans the payload out to every `LexicalBlockGutter`, since they all
sit beside the same block. Extensions never ride these: they push over their own
id-routed extension channel (see [extensions.md](extensions.md)).

## Update tags

`blazor-lexical-silent` (`SILENT_UPDATE_TAG`) lives in `tags.ts` alongside
`HISTORY_MERGE_TAG`. Extensions reach it as `setup.silentUpdateTag` — never a literal.
Reserve it for edits the user did not make: a silently-tagged *user* edit would never reach
the host, because the content push in `create()`'s update listener skips tagged updates.

The `silent` argument on `setText`/`setHtml`/`setMarkdown`/`setEditorStateJson` (C#
`Set*Async(…, silent: true)`) is the same pair of tags applied to an app-driven load — a
remote revision, a server refresh — so the host is not echoed back what it just applied and
the user's next undo does not wobble past it. The first three ride `editor.update`, whose
`tag` option takes an array, so they carry both tags (the `SILENT` constant in `index.ts`).

**`setEditorStateJson` is the one exception to "the tag is the contract."**
`editor.setEditorState` is not `editor.update`: its `EditorSetOptions.tag` is a *single*
string, and an outer tagged `editor.update` does not help — `setEditorState` force-commits
the outer pending state first, which resets the accumulated tags before the real commit.
So the two halves are split: `history-merge` travels as the tag (only Lexical can act on
it), and the silence is a `create()`-scoped counter (`silentApplyDepth`) that
`Instance.applyStateJson` raises around the call and the update listener checks alongside
the tag. `setEditorState` commits synchronously, so the bracket covers the listener; if
that ever changed, the flag fails open — one echoed push, nothing lost. Extensions get no
such flag: `setup.silentUpdateTag` remains their only route.

## Initial content ordering

Initial content is applied inside `create()` — after the core plugins, *before*
`registerHistory` and the update listener, with `{ discrete: true }`. That ordering is what
makes a preloaded document paint in the first frame, sit outside the undo stack, and raise
no content push; moving it quietly breaks all three.
