# Editor

Editor is a desktop text editor for Linux built with
[Avalonia](https://avaloniaui.net/), [AvaloniaEdit](https://github.com/AvaloniaUI/AvaloniaEdit),
TextMate grammars and [LiveMarkdown.Avalonia](https://github.com/DearVa/LiveMarkdown.Avalonia).

![Editor showing Markdown source, a live Mermaid preview, and other tabs](docs/editor.png)

## Features

- A tabbed workspace with one editor per open file. Each tab owns its document,
  undo stack, caret/selection, language, folding state, search panel and Markdown
  preview state. The shell uses a subtle rule beneath the menu bar and a slightly
  tinted tab strip; the selected tab takes the editor surface color and joins the
  editor.
- A top menu bar, a bottom status bar and a welcome panel with **New File** and
  **Open File...** when no tabs are open. **Help > About Editor** shows the
  version, project links, license and credits.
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
  applies a shared 50–200% scale to both areas, with `Ctrl++`, `Ctrl+-`, `Ctrl+0`
  and Ctrl+wheel shortcuts and a status-bar zoom readout. Preferences and zoom
  persist across restarts. Preview code blocks stay monospaced.
- **View > Theme** switches the application between the system theme, Light and
  Dark. The choice persists; dialogs, the editor and the Markdown preview update
  together, and the window/taskbar icon follows the desktop light or dark theme.
- Open file-backed documents are monitored for external changes by a single
  service. A changed or deleted file shows a reload indicator in its tab; click
  it or use **Reload from Disk** in the tab context menu to load the on-disk
  version. Reloading preserves the current language selection and caret, and asks
  before discarding unsaved local changes. Saving a dirty file whose on-disk
  contents changed first asks before overwriting those changes.
- Save, Save As, **Save All** and duplicate-open protection. **Save All** saves
  every dirty or non-empty untitled tab and asks once before overwriting any
  externally changed files. File-backed documents prompt with Save / Don't Save /
  Cancel when closing a dirty tab or the window.
- A persistent cache for untitled documents. New unsaved documents are written
  continuously and restored automatically on the next launch, even when the
  window was closed normally. They are removed when explicitly discarded with
  Close Tab or when saved to a file.
- File encodings are detected from BOM markers (UTF-8, UTF-16 LE/BE, UTF-32
  LE/BE) and written back with the same encoding and BOM. The status bar shows
  the active document's encoding, including BOM information. Files containing NUL
  bytes are rejected as binary. Other non-BOM files are read as UTF-8 with
  replacement fallback.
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
`${XDG_STATE_HOME:-$HOME/.local/state}/editor/drafts` and global appearance
preferences (theme, fonts and zoom) are in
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
| Save All | Ctrl+Alt+S |
| Close tab | Ctrl+W |
| Exit | Ctrl+Q |
| Find / Replace... | Ctrl+F / Ctrl+H |
| Find next / previous | F3 / Shift+F3 |
| Undo / Redo | Ctrl+Z / Ctrl+Y |
| Cut / Copy / Paste / Select All | Ctrl+X / Ctrl+C / Ctrl+V / Ctrl+A |
| Zoom In / Zoom Out | Ctrl++ (or Ctrl+=) / Ctrl+- / Ctrl+wheel up / down |
| Reset Zoom | Ctrl+0 |

## Build, run and test

Requirements: .NET 10 SDK on Linux (Avalonia 12 and AvaloniaEdit 12 are restored
from NuGet).

```bash
git clone https://github.com/jt-at-home/Editor.git
cd Editor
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

To build a distribution AppImage:

```bash
packaging/build-appimage.sh
```

The script downloads the pinned `appimagetool`, publishes a self-contained
application, and writes `artifacts/Editor-<version>-x86_64.AppImage` plus its
`.zsync` update file. The version comes from `git describe`; set `EDITOR_VERSION`
to override the filename. Building requires the `zsync` package (`zsyncmake`).
The AppImage includes the application, icon, desktop-entry metadata and
GitHub-release update information pointing at the `latest` release.

The `dotnet-desktop.yml` GitHub Actions workflow builds the AppImage on every
push to `main` and uploads it as a workflow artifact. When a GitHub release is
published, the workflow attaches the matching AppImage and `.zsync` file to that
release.

The solution contains:

| Project | Purpose |
| --- | --- |
| `src/Editor.Core` | Language catalog, folding strategies, document sessions, file codec, draft store and formatting |
| `src/Editor` | Avalonia application: menu/status shell, tabs, editor view, preview and dialogs |
| `tests/Editor.Core.Tests` | xUnit tests for the Core project |
| `packaging` | Linux desktop entry template, icon assets, MIME list, installer and AppImage builder |
| `docs` | README screenshot and a demo document for the preview |

The About dialog reads the assembly version; update `<Version>` in
`src/Editor/Editor.csproj` when preparing a release.

The Core test suite covers language detection and folding families, file codec
round-trips, document sessions, draft and settings persistence, file-change
tracking, and formatting providers, including injected external-tool failures
and timeouts. The UI is verified manually with the installed build on Linux/X11.

## Install on Linux

### Download the AppImage

Prebuilt AppImages are attached to [Releases](https://github.com/jt-at-home/Editor/releases).
Download the latest `Editor-<version>-x86_64.AppImage`, make it executable, and
run it:

```bash
chmod +x Editor-0.1.2-x86_64.AppImage
./Editor-0.1.2-x86_64.AppImage
```

The AppImage is self-contained and does not require the .NET SDK. It uses FUSE 2;
if FUSE is unavailable, run it with:

```bash
APPIMAGE_EXTRACT_AND_RUN=1 ./Editor-0.1.2-x86_64.AppImage
```

The AppImage embeds GitHub-release update information, and every release includes
the matching `.zsync` file. Gear Lever and AppImageUpdate can therefore check for
and download newer releases directly.

### Install from source

The source installer targets XDG-compliant Linux desktops and has been developed
and verified on Linux Mint.

```bash
packaging/install-linux.sh
```

The script publishes a self-contained, ReadyToRun `linux-x64` application, then installs:

- application directory: `~/.local/lib/editor` (override with `EDITOR_INSTALL_DIR`);
- desktop entry: `${XDG_DATA_HOME:-~/.local/share}/applications/editor.desktop`;
- icon: `${XDG_DATA_HOME:-~/.local/share}/icons/hicolor/scalable/apps/editor.svg`.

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
installed pencil-and-notepad icon; the window/taskbar icon follows the desktop
light or dark theme. The installer deliberately does not create an `editor`
command on `PATH`; users launch it from the application menu, the Open With menu,
or their file associations.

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
  `MainWindow` loads global theme, font and zoom settings before restoring
  documents, applies them to every existing and future tab, and serializes
  changes; the Fonts dialog enumerates installed families on demand, while
  preview family, size and zoom update dynamic LiveMarkdown resources without
  forcing the preview stack to load. A single `DocumentFileChangeService` polls
  every open file-backed tab through `FileChangeTracker` and drives the reload
  indicator; reloading preserves the language, caret and selection and requires
  confirmation when the buffer has unsaved edits. Saves refresh the tracker first
  and ask before overwriting external changes; Save All performs that preflight
  once for all dirty files. The editor context menu contains edit, fold, wrap and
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
tabs after a restart (only untitled drafts are restored), recent files, a general
options UI beyond the View menu appearance controls, file trees,
LSP/completion, git integration or installers for other platforms. Folding is a
best-effort per language family, not a complete AST parser. Search is AvaloniaEdit's in-document
`SearchPanel`. Formatting is whole-document and available only where a provider
exists; it does not auto-format on save, and it has no settings UI. The tab
context menu does not include current-caret fold actions. The app is not a
sandboxed Flatpak/Snap package.

The Linux `.desktop` entry passes `%F`; multiple startup files are all opened.
Unknown or unreadable paths are reported in a dialog while any readable files
continue to open.

## License

MIT. See [LICENSE](LICENSE).
