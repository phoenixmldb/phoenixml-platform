# Phoenixml Editor marketing captures

The screenshots are current for Editor 0.21:

- `01-tree-editor.png` — XML/XSD tree editing and schema-aware vocabulary.
- `02-xquery-editor.png` — XQuery editing with semantic highlighting and outline.
- `03-xslt-editor.png` — XSLT editing with semantic highlighting.
- `04-debugger-paused.png` — XSLT debugger paused at a template, with trace variables and controls.

## Capture checklist

1. Use a clean 1500x920 window on a dark Omarchy/Fluent theme.
2. Use sample documents from `docs/marketing/samples/` and avoid personal file paths.
3. For debugger captures, pause on a visible template/function line and keep output controls visible.
4. Strip PNG metadata and verify no credentials, user names, or unrelated windows remain.

```bash
magick mogrify -strip docs/marketing/screenshots/*.png
```

