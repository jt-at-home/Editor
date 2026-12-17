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
- A Markdown preview that is created lazily when opened from the tab icon. The
  source/preview split is a resizable grid splitter. The preview updates live
  while typing, renders Mermaid diagrams, supports SVG and bitmap images, and
  uses the file's directory as the image base path.
- Save, Save As and duplicate-open protection. File-backed documents prompt with
  Save / Don't Save / Cancel when closing a dirty tab or the window.
- A persistent cache for untitled documents. New unsaved documents are written
  continuously and restored automatically on the next launch, even when the
  window was closed normally. They are removed when explicitly discarded with
  Close Tab or when saved to a file.
- File encodings are detected from BOM markers (UTF-8, UTF-16 LE/BE) and written
  back with the same encoding and BOM. Files containing NUL bytes are rejected as
  binary. Other non-BOM files are read as UTF-8 with replacement fallback.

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

The default draft directory is
`${XDG_STATE_HOME:-$HOME/.local/state}/editor/drafts`. Set
`EDITOR_STATE_DIR` to override the state root (the installer and test runs can
therefore use isolated state). The executable has no settings UI; these paths are
the whole persistent state.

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

The solution contains:

| Project | Purpose |
| --- | --- |
| `src/Editor.Core` | Language catalog, folding strategies, document sessions, file codec and draft store |
| `src/Editor` | Avalonia application: monitor/menu/status shell, tabs, editor view, preview and dialogs |
| `tests/Editor.Core.Tests` | xUnit tests for the Core project |
| `packaging` | Linux desktop entry template, MIME list and installer |
| `legacy/AvaloniaEditPoc` | Archived earlier proof of concept |

The Core test suite covers language detection and folding families, file codec
round-trips, document sessions, draft records and the file-backed draft store.
The application layer was exercised with the installed build using live X11
interaction: menu and shortcut actions, tabs, syntax highlighting, folds, search,
Markdown/Mermaid/SVG preview, splitter resizing, Save/Save As, unsaved-changes
dialogs, draft recovery, and desktop-entry/file-association launch both with and
without file arguments.

## Install on Linux Mint

```bash
packaging/install-linux.sh
```

The script publishes a self-contained `linux-x64` application, then installs:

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

- **Editor.Core** has no Avalonia dependency. `EditorLanguageCatalog` generates
  its 63-entry list (62 grammars plus Plain Text) from the grammar registry at
  startup, applies display-name aliases, and maps languages to folding strategies.
  `DocumentSession` owns a `TextDocument`, file metadata, dirty tracking, encoding
  handling and language selection. `FileDraftStore` persists untitled-document
  records.
- **Editor** is a view-first Avalonia application. `MainWindow` owns tab
  lifecycle and file/draft policy; `DocumentTab` owns one tab's header, editor
  view and draft timer; `DocumentTabView` owns AvaloniaEdit, its TextMate
  installation, the per-tab `SearchPanel`, its `FoldingManager` and the lazy
  LiveMarkdown preview. Dialogs are explicit modal windows with no MVVM framework.
- AvaloniaEdit control services are attached per tab. The TextMate installation
  and theme are updated on application theme changes.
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
`SearchPanel`. The app is not a sandboxed Flatpak/Snap package.

The Linux `.desktop` entry passes `%F`; multiple startup files are all opened.
Unknown or unreadable paths are reported in a dialog while any readable files
continue to open.
