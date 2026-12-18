# Editor

Editor is a desktop text editor for Linux built with
[Avalonia](https://avaloniaui.net/), [AvaloniaEdit](https://github.com/AvaloniaUI/AvaloniaEdit),
TextMate grammars and [LiveMarkdown.Avalonia](https://github.com/DearVa/LiveMarkdown.Avalonia).

It is a green-field implementation. The earlier AvaloniaEdit proof of concept is
archived under [`legacy/AvaloniaEditPoc`](legacy/AvaloniaEditPoc) for reference and
is not part of the solution.

![Editor showing Markdown source, a live Mermaid preview, and other tabs](docs/editor.png)

## Features

- A tabbed workspace with one editor per open file. Each tab owns its document,
  undo stack, caret/selection, language, folding state, search panel and Markdown
  preview state.
- A top menu bar, a bottom status bar and a welcome panel with **New File** and
  **Open File...** when no tabs are open.
- TextMate syntax highlighting for 62 grammars from `TextMateSharp.Grammars`
  plus a Plain Text fallback. The language is detected from the file name by
  longest known suffix; unknown files open as Plain Text. The status-bar language
  selector can override the detected language for one tab.
- File names (including arguments passed by Linux file associations) open the
  matching editor language.
- Best-effort code folding by language family:
  - braces/brackets: C, C++, C#, Java, JavaScript/TypeScript (including JSX/TSX),
    Go, CSS/SCSS/Less, JSON/JSONC, PHP, PowerShell, R, Swift, Dart, Groovy and the
    other C-like grammars;
  - indentation: CoffeeScript, Docker Compose, F#, Jade, Python and YAML;
  - markup: HTML and XML/XSL;
  - Markdown headings.
- One AvaloniaEdit `SearchPanel` per tab with find, replace, find-next and
  find-previous (Ctrl+F, Ctrl+H, F3, Shift+F3). Search state stays with its tab.
- Cut, Copy, Paste, Collapse All, Expand All, Word Wrap and Format Document are
  available from the text editor's context menu. Word Wrap is a per-tab toggle.
- The tab-header context menu contains Copy File Name, Copy File Path, Close,
  Close Others, Close Tabs to the Left, Close Tabs to the Right and Close All.
  The copy commands are disabled for untitled drafts. Right-clicking an inactive
  tab targets it without switching tabs; each close command follows the normal
  unsaved-changes prompt and stops if the prompt is cancelled.
- Whole-document formatting with undo support. C#, XML/XSL and JSON work in-process;
  optional tools on `PATH` extend formatting to JavaScript/TypeScript, HTML, CSS,
  Markdown, YAML, C/C++, Java, Python, Go and Rust (details below).
- A Markdown preview that is created lazily when opened from the tab icon. The
  source/preview split is a resizable grid splitter. The preview updates live
  while typing, renders Mermaid diagrams, supports SVG and bitmap images, and
  uses the file's directory as the image base path. Top-level raw HTML blocks
  are converted into native Markdown, which restores README-style hero headers
  (logo, title, tagline and linked badge images). Markdown soft line breaks
  reflow inside paragraphs, and HTML image dimensions are honored while
  preserving aspect ratio.
- Preview links are actionable: `http`/`https`/`mailto`/`ftp` links open with the
  system handler, same-document `#heading` links jump to GitHub-style heading
  anchors, relative links to existing local files open in Editor, and directory
  links open the system file manager.
- Global typography preferences under **View > Fonts...**. Choose an installed
  fixed-pitch editor family and base size, and a separate Markdown preview family
  (any installed family, or the theme default) and base size. **View > Zoom**
  applies a shared 50–200% scale to both areas, with `Ctrl++`, `Ctrl+-` and
  `Ctrl+0` shortcuts and a status-bar zoom readout. Preferences and zoom persist
  across restarts. Preview code blocks stay monospaced.
- Save, Save As and duplicate-open protection. File-backed documents prompt with
  Save / Don't Save / Cancel when closing a dirty tab or the window.
- A persistent cache for untitled documents. New unsaved documents are written
  continuously and restored automatically on the next launch, even when the
  window was closed normally. They are removed when explicitly discarded with
  Close Tab or when saved to a file.
- File encodings are detected from BOM markers (UTF-8, UTF-16 LE/BE) and written
  back with the same encoding and BOM. Files containing NUL bytes are rejected as
  binary. Other non-BOM files are read as UTF-8 with replacement fallback.
- Lazy startup work: the language catalog, editor and Markdown style stacks, and
  the Markdown renderer are loaded only when needed; background tabs activate their
  TextMate grammar and folding on first selection. Published builds use
  ReadyToRun to reduce first-launch JIT cost.

## Draft recovery

Untitled documents are a first-class persistence case:

- Each untitled tab has a stable draft id, an `Untitled N` number, and a JSON
  draft file containing its text, language (including whether it was chosen
  manually), dirty flag, caret, selection, preview visibility and title.
- Draft writes are atomically replaced (temporary file plus rename) and serialized
  per tab. The cache is throttled to at least one save every 250 ms during
  continuous typing and is also flushed when the window closes.
- Normal window close keeps untitled drafts. An explicit **Close Tab** of an
  untitled tab asks Save / Discard / Cancel and explains that discarding removes
  the cached draft. **Save As** deletes the draft once the file has been written.
- Startup restores the drafts before any file arguments from the desktop entry
  are opened, so both restored drafts and requested files can be open together.

Settings live in the same state root as drafts. By default, drafts are under
`${XDG_STATE_HOME:-$HOME/.local/state}/editor/drafts` and global font/zoom
preferences are in
`${XDG_STATE_HOME:-$HOME/.local/state}/editor/settings.json`. Set
`EDITOR_STATE_DIR` to override the state root (the installer and test runs can
therefore use isolated state); drafts then live in `$EDITOR_STATE_DIR/drafts`
and settings in `$EDITOR_STATE_DIR/settings.json`. The **Fonts** dialog is the
settings UI for these preferences.

## Formatting

`Format Document` in the editor context menu formats the whole buffer, not just
the selection. Formatting is asynchronous, never writes to disk by itself, and applies
as a single undo step. The result is applied only if the document's text and
language have not changed while the formatter was running. Errors and missing
formatters are reported without changing the buffer.

In-process providers:

- C# and XML/XSL: [CSharpier](https://github.com/belav/csharpier) through the
  `CSharpier.Core` package.
- JSON: `System.Text.Json` with two-space indentation.

Optional tools found on `PATH` are used when the in-process providers do not
cover the language:

- Prettier: JavaScript/TypeScript and JSX/TSX, HTML, CSS/SCSS/Less, JSONC,
  Markdown, YAML and Docker Compose.
- clang-format: C, C++, CUDA C++, Objective-C/Objective-C++ and Java.
- Black, Ruff or YAPF: Python.
- gofmt: Go.
- rustfmt: Rust.

Optional tools are resolved only when Format Document is invoked. A language with
no installed formatter keeps the menu item available and shows the applicable tool
names. No formatter settings UI or auto-format-on-save is included.

## Shortcuts

| Action | Shortcut |
| --- | --- |
| New file | Ctrl+N |
| Open... | Ctrl+O |
| Save / Save As... | Ctrl+S / Ctrl+Shift+S |
| Close tab | Ctrl+W |
| Exit | Ctrl+Q |
| Find / Replace... | Ctrl+F / Ctrl+H |
| Find next / previous | F3 / Shift+F3 |
| Undo / Redo | Ctrl+Z / Ctrl+Y |
| Cut / Copy / Paste / Select All | Ctrl+X / Ctrl+C / Ctrl+V / Ctrl+A |
| Zoom In / Zoom Out / Reset Zoom | Ctrl++ (or Ctrl+=) / Ctrl+- / Ctrl+0 |

## Build, run and test

Requirements: .NET 10 SDK on Linux (Avalonia 12 and AvaloniaEdit 12 are restored
from NuGet).

```bash
dotnet build Editor.sln
dotnet test tests/Editor.Core.Tests/Editor.Core.Tests.csproj
dotnet run --project src/Editor/Editor.csproj
```

Open files from the command line, which is also how Linux file associations
launch Editor:

```bash
dotnet run --project src/Editor/Editor.csproj -- path/to/Program.cs path/to/notes.md
```

A manual release publish with the same ReadyToRun setting used by the installer:

```bash
dotnet publish src/Editor/Editor.csproj -c Release -r linux-x64 \
  --self-contained true -p:PublishReadyToRun=true -o artifacts/linux-x64
```

The solution contains:

| Project | Purpose |
| --- | --- |
| `src/Editor.Core` | Language catalog, folding strategies, document sessions, file codec, draft store and formatting |
| `src/Editor` | Avalonia application: monitor/menu/status shell, tabs, editor view, preview and dialogs |
| `tests/Editor.Core.Tests` | xUnit tests for the Core project |
| `packaging` | Linux desktop entry template, MIME list and installer |
| `legacy/AvaloniaEditPoc` | Archived earlier proof of concept |

The Core test suite covers language detection and folding families, file codec
round-trips, document sessions, draft records, the file-backed draft store, global
settings normalization and persistence, and
formatting providers (including injected external-tool selection, errors and
timeouts). The application layer was exercised with the installed build using live
X11 interaction: menu and shortcut actions, the editor context menu and tab-header
copy/close menus (including inactive-tab targeting, disabled copy commands on
untitled drafts and dirty-cancel handling), global font/size selection, shared
zoom and restart persistence, lazy preview typography, clipboard/folding commands
and Word Wrap, syntax highlighting, search,
Markdown/Mermaid/SVG preview (including raw HTML README hero headers and
soft-break paragraph reflow), link navigation (heading anchors, local files and
external URLs), splitter resizing, C#/XML/JSON formatting, external-formatter
stale-result protection,
unsaved-changes dialogs, draft recovery (including deferred preview restoration),
and desktop-entry/file-association launch both with and without file arguments.

## Install on Linux Mint

```bash
packaging/install-linux.sh
```

The script publishes a self-contained, ReadyToRun `linux-x64` application, then installs:

- application directory: `~/.local/lib/editor` (override with `EDITOR_INSTALL_DIR`);
- desktop entry: `${XDG_DATA_HOME:-~/.local/share}/applications/editor.desktop`.

It registers Editor as an **available handler** for the MIME types listed in
[`packaging/mime-types.txt`](packaging/mime-types.txt): plain text, Markdown,
JSON, XML, HTML, CSS, JavaScript/TypeScript, C/C++/C#, Java, Go, Rust, Python,
PHP, Ruby, Perl, shell scripts, YAML, SQL, Lua, TeX, diff and other common source
formats. Existing default applications are not changed.

To make Editor the default handler for those types:

```bash
packaging/install-linux.sh --set-default
```

The flag is the only thing that calls `xdg-mime default`. The launcher uses the
stock `accessories-text-editor` icon. The installer deliberately does not create
an `editor` command on `PATH`; users launch it from the application menu, the
Open With menu, or their file associations.

The file-association list is curated rather than derived from every grammar
extension. For example, `.ts` is not registered because Linux systems may map it
to `video/mp2t`; users can still choose Editor from **Open With**.

The installer also updates the desktop database when `update-desktop-database` is
available and validates the generated desktop entry when
`desktop-file-validate` is available.

To remove the user-local installation:

```bash
rm -f "$HOME/.local/share/applications/editor.desktop"
rm -rf "$HOME/.local/lib/editor"
update-desktop-database "$HOME/.local/share/applications" 2>/dev/null || true
```

## Architecture

- **Editor.Core** contains no UI layer; it uses AvaloniaEdit's document/folding
  primitives. `EditorLanguageCatalog` builds its 63-entry list (62 grammars plus
  Plain Text), display-name aliases and folding-strategy map from the grammar
  registry when first needed. `DocumentSession` owns a `TextDocument`, file
  metadata, dirty tracking, encoding handling and language selection.
  `FileDraftStore` persists untitled-document records, and
  `FileEditorSettingsStore` persists the global appearance settings. The
  formatting namespace contains the CSharpier/JSON providers and the optional
  external-tool runner.
- **Editor** is a view-first Avalonia application. `MainWindow` owns tab
  lifecycle, startup ordering and file/draft policy; `DocumentTab` owns one tab's
  header, editor view and draft timer; `DocumentTabView` owns AvaloniaEdit, its
  lazily activated TextMate installation and `FoldingManager`, the per-tab
  `SearchPanel` (installed on first search), and the lazy LiveMarkdown preview.
  The preview host handles link activation and uses Markdig's generated heading
  IDs for anchors; local-file links are routed back through the tab to
  `MainWindow` for opening. A small HTML-to-Markdown preprocessor restores
  top-level raw HTML blocks, a custom line-break node makes Markdown soft breaks
  reflow, and an image-size node hook keeps HTML image dimensions aspect-aware.
  `MainWindow` loads global font/zoom settings before restoring documents, applies
  them to every existing and future tab, and serializes changes; the Fonts dialog
  enumerates installed families on demand, while preview family, size and zoom
  update dynamic LiveMarkdown resources without forcing the preview stack to
  load. The editor context menu contains edit, fold, wrap and
  format commands; the tab-header context menu contains copy and close
  operations. Both are built on first open. Dialogs are explicit modal windows
  with no MVVM framework.
- AvaloniaEdit and Markdown style/resource includes are registered on first use.
  The TextMate installation and theme are updated on application theme changes.
  The language catalog is skipped entirely for an empty workspace with no drafts.
- `TextFileCodec` preserves BOM/encoding when it can and refuses binary files.
- The draft store uses one JSON file per draft, an in-process gate around
  read-modify-write operations, and atomic rename replacement. On load it ignores
  malformed records so one bad file cannot prevent the rest of the drafts from
  being restored.

## Non-goals and limitations

This project is intentionally focused on the desktop editing workflow described
above. It does not implement single-instance IPC, restoring open file-backed
tabs after a restart (only untitled drafts are restored), recent files, an
options UI, external file-change watching, file trees, LSP/completion, git
integration or installers for other platforms. Folding is a best-effort per
language family, not a complete AST parser. Search is AvaloniaEdit's in-document
`SearchPanel`. Formatting is whole-document and available only where a provider
exists; it does not auto-format on save, and it has no settings UI. The tab
context menu does not include current-caret fold actions. The app is not a
sandboxed Flatpak/Snap package.

The Linux `.desktop` entry passes `%F`; multiple startup files are all opened.
Unknown or unreadable paths are reported in a dialog while any readable files
continue to open.
