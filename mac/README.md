# Branch for Mac

This is a preview for macOS 14 or later. Look in Apple menu → About This Mac. If it says **Chip** and lists an Apple M-series processor, use **Branch-macOS-Apple-Silicon.zip**. If it says **Processor** and lists Intel, use **Branch-macOS-Intel.zip**.

1. Download the matching archive from the official Branch release. Compare its checksum with SHA256SUMS.txt using `shasum -a 256` and the archive name.
2. Extract the ZIP in Finder. Drag **Branch.app** to Applications and open it. The runtime is included. The preview has an ad hoc signature and no Apple notarization. Gatekeeper may block it. See [Apple’s guidance for opening downloaded apps](https://support.apple.com/en-us/102445). Keep system security enabled.
3. Choose an agent or close setup for local use. Searches, the map and duplicate review work without AI. If prompted by macOS, allow only the folders you want Branch to inspect.

## Projects, File DNA and Free up 10 GB

These tools use eligible files in Home. Projects groups names across folders. File DNA checks exact copies and suggests related versions. For a cleanup plan, enter a target, review the proposed files and keepers, then confirm to move selected paths to Trash. Old installers and caches are optional and may be unique. APFS clones can share disk blocks, so logical sizes can overstate recoverable space. See the [feature guide](../README.md#projects-file-dna-and-cleanup-goals).

## Explore storage

Branch starts in Home. Select **This Mac** for the accessible startup volume, or **Open folder** for another volume. File counts and sizes are estimates. Links, protected folders, the Trash, virtual filesystems and redundant system mounts can be skipped. Large trees and the startup volume may need manual refresh. Opening cloud folders can contact the sync provider.

Select a branch to focus on a folder. Double-click a folder in the list to open it or a file to reveal it in Finder. Search matches the active folder recursively. **Largest files** and **Older files** show up to 3,000 results. Older files uses modification date, which cannot predict future use.

**Duplicates** compares content using SHA-256. It starts with files of at least 1 MB. The review shows the retained path and lets you select extra copies. Review every path before confirming. Changes are limited to eligible items under Home. Folder removal includes everything inside. Moving to Trash can propagate to synced devices. Logical size can overestimate savings on APFS. Verify backups before emptying Trash.

## Agents and updates

Choose **Ask Branch** to ask about a selected item. Install Codex CLI or Claude Code separately for browser sign-in. Branch looks in ~/.local/bin, /opt/homebrew/bin and /usr/local/bin. Signing in can change the account used outside Branch. The CLI manages credentials. You can also use a local Ollama model or Search only. Cloud questions send the shown name, size and file count plus your question and up to three prior exchanges. Your own account limits apply.

Update checks contact GitHub at launch and every 24 hours by default. Turn them off under **Updates**. Mac installs are manual. Quit Branch and replace the application in Applications. Preferences are stored under the current user’s local application data folder. No file index is uploaded.

## Build

Use .NET 10, Python 3 and the macOS command line tools. From the repository root run `python3 mac/package.py` for both archives. On Windows, supply `--rcodesign` with the path to the verified apple-codesign executable. These builds use local ad hoc signatures only. For public distribution without Gatekeeper warnings, the publisher needs an Apple Developer ID certificate, hardened runtime signing and Apple notarization.
