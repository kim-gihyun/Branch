# Release notes

## 1.1.1

- Enable automatic updates by default for users without a saved preference.
- Preserve existing choices. Uncheck **Updates → Automatic updates** to opt out.
- On v1.1.0 with automatic updates off, choose **Updates → Check now** and reopen Branch. On v1.0.0, download the portable build once.

## 1.1.0

- Choose Codex, Claude Code, a local Ollama model, or search only in Ask Branch.
- Opt in to verified updates from GitHub. Reopen Branch to use a downloaded release.
- Scan folders in parallel, compare file samples concurrently and cache unchanged content hashes for repeat scans.
- Keep full duplicate checks and the confirmation step before recycling.

## 1.0.0

- Explore a radial storage map or switch to a tree view.
- Search indexed drives and sort files by size, name or date.
- Review inactive files separately from verified duplicate groups.
- Select multiple extra copies and confirm a grouped list of paths before recycling.
- Browse supported chatbot outputs and optionally ask about selected files.

### Limitations

Windows x64 only. The app is unsigned. First scans and content verification can take several minutes. A cached index may lag behind the file system. A batch may partially complete if Windows interrupts it. There is no automatic emptying of the Recycle Bin.
