# Release notes

## 1.3.0

- Explore suggested projects across folders and filter their maps by file type.
- Inspect verified copies, possible revisions, exports and related documents in File DNA.
- Build a cleanup plan for a custom storage goal. Review every path, see protected copies and confirm before moving anything to the bin.
- Open these three local tools from Ask Branch on Windows or Mac.

## 1.2.0

- Add a macOS 14+ preview for Apple Silicon and Intel. See the [Mac guide](mac/README.md) for installation and limitations.

### Windows

- Choose **Install & restart** after Branch verifies a download, or **Later** to use the update on the next launch.
- Choose an agent the first time you open a release. Return to setup from **Ask Branch → Agent**.
- Connect an existing ChatGPT or Claude subscription, sign in through the installed CLI, or use local Ollama or Search only.
- Keep file changes under your control. Branch blocks restarts during file operations and warns before closing an active conversation or review.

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
