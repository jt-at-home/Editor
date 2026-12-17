# Editor

A desktop editor with **syntax highlighting**, code folding and a live Markdown preview.

```mermaid
flowchart LR
    Source[Markdown source] --> Editor[Editor]
    Editor --> Preview[Live preview]
```

```csharp
var tabs = new[] { "demo.md", "README.md", "DocumentTab.cs" };
```

- Tabbed editing with independent search and folding
- A resizable Markdown preview
- Mermaid diagrams, SVG images and highlighted code fences
