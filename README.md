# Branch

A storage explorer for Windows and macOS that maps folders by size, finds duplicate files and shows exactly which copies you would keep. The storage tools run locally without an account.

![Storage review with three extra copies selected in a fictional library](docs/preview.png)

## Download

Choose your computer on the [Releases page](https://github.com/kim-gihyun/Branch/releases/latest).

| Computer | Archive |
| --- | --- |
| Windows x64 | Branch-win-x64.zip |
| Mac with an Apple M-series chip | Branch-macOS-Apple-Silicon.zip |
| Mac with an Intel processor | Branch-macOS-Intel.zip |

## Projects, File DNA and cleanup goals

- **Projects** links files across folders using shared words in names and nearby folders. Choose a category on the map to filter the list or the center to show everything. These are suggestions. The files stay in place.
- **File DNA** compares a selected file with other local files. A full SHA-256 match identifies identical contents. Possible revisions, exports, text similarities and filename references are clues. They do not establish authorship, editing history or which file is the original.
- **Free up 10 GB** opens a planner. Enter your own target in decimal GB and choose **Build plan**. Branch starts with extra copies of files at least 1 MB in size. If you opt in, it can fill a gap with old installer candidates in Downloads and recognized build or media caches. These may be unique. The age threshold is 180 days. Check every path, including the protected copy, before confirming. Storage estimates can differ from actual savings, especially for shared storage blocks on Mac. Space is normally reclaimed after emptying the bin.

![Example project across six folders, grouped by file type](docs/projects.png)

The tools work without a connected agent. Try “show my projects”, “file DNA” or “free up 5 GB” in Ask Branch. They look at accessible local fixed drives on Windows and Home on Mac. Protected, hidden, linked and certain cloud and build folders are skipped. Projects and File DNA can reuse a recent list of names for two minutes. Choose **Refresh** to rescan. A cleanup plan always rechecks selected files and keepers after confirmation.

## Run on macOS 14 or later

Check **Apple menu → About This Mac** for your chip. Extract the matching ZIP and drag **Branch.app** to Applications. The Mac preview includes the runtime and uses an ad hoc signature. It has no Apple Developer ID signature or notarization, so Gatekeeper may prevent it from opening. See [Apple’s guidance](https://support.apple.com/en-us/102445).

The Mac preview includes the folder map, Finder integration, search, duplicate review, Trash confirmation and Ask Branch. It starts in Home and can scan the accessible startup volume or a selected folder. It uses modification dates for older files. Update checks are automatic, with manual installation. Read the [Mac guide](mac/README.md) for permissions, differences and build instructions. The remaining sections describe Windows.

## Run on Windows x64

1. Download **Branch-win-x64.zip** from the repository's Releases page. The source archive is for development.
2. Extract the zip and open **Branch.exe** as a normal user. The portable build includes the .NET desktop runtime. The executable has no Windows Authenticode certificate.
3. Wait for the first index to finish. On later launches, Branch opens the cached map while refreshing the index.

To check a downloaded release, run `Get-FileHash .\Branch-win-x64.zip -Algorithm SHA256` in PowerShell and compare the result with the release's `SHA256SUMS.txt`.

## Updates

Starting with v1.1.1, automatic updates are on by default unless you have saved a different preference. Branch checks GitHub at launch and every 24 hours while open. To opt out, uncheck **Updates → Automatic updates**. **Check now** downloads a newer release once without changing this setting.

If you have v1.0.0, download the portable build once. If you have v1.1.0 with automatic updates off, choose **Updates → Check now** and reopen Branch. An explicit opt-out stays in effect after upgrading.

Branch verifies the publisher signature over the version and executable digest before accepting an update. Starting with v1.2.0, click **Install & restart** when the banner appears, or **Later** to use the download at the next launch. The action is also in **Updates** once a download is ready. Users upgrading from v1.1.x should close and reopen the app once after downloading. Keep launching the same shortcut.

If a download fails, keep using your current copy. Cached releases stay under `%LOCALAPPDATA%\Branch\Updates`. To revert to the original portable build, turn off automatic checks, close Branch and clear the cached versions. Source builds do not redirect to cached versions when launched through the .NET SDK.

## Review duplicates

Press **Ctrl + K** and choose **Scan this PC**. The default minimum size is 1 MB. Choose **All sizes** to include smaller nonempty files.

1. In **Extra copies**, check individual files or use **Select all**. The highlighted row controls file details. Only checked rows go into a batch.
2. Choose **Review**. Each group starts with the full path of the copy Branch will keep. The proposed keeper favors locations outside Downloads, then more recent access and shorter paths. Unchecked files stay where they are.
3. Check every path. **Cancel** closes the review without changing any files. Choose **Recycle** only when the list is correct.

![Confirmation showing the keep and recycle paths for two fictional groups](docs/confirm.png)

Branch rechecks every listed file against its full SHA-256 digest before submitting a batch to the Windows Recycle Bin. A mismatch, missing file, unsupported link or failed check stops the batch before submission. Windows can interrupt a batch after submission, so check the result and rescan. Cancel any Windows offer to permanently delete files.

Equal content does not make two paths interchangeable. Software may need both. Keep backups and check sync settings before removing anything. The estimated space uses allocated file size. Recycling alone does not free that space until the bin is emptied.

## Connect an agent

Branch offers setup on the first normal launch of each version. **Later** keeps your current choice. New users start with **Search only** until they select an agent. Reopen setup anytime with **Ctrl + I → Agent**.

1. For ChatGPT or Claude, choose **Use** for a detected subscription session. **Sign in** and **Switch account** start the provider’s browser flow through its installed CLI. This can change the account used by the CLI outside Branch.
2. If the CLI is missing, choose **Get CLI** for the official instructions, then **Refresh**. Branch needs [Codex CLI](https://developers.openai.com/codex/cli/) or [Claude Code](https://code.claude.com/docs/en/setup). A desktop chat app alone may lack the CLI. If the browser does not open, run `codex login` or `claude auth login --claudeai` in a terminal and refresh.
3. Once sign-in is confirmed, Ask Branch opens. Choose a file or folder and preview any optional sample before sending. Cloud requests use your own allowance.
4. For local use, start Ollama and choose **Models**, or select **Search only** to skip AI altogether.

## Other tools

| Shortcut | Action |
| --- | --- |
| Ctrl + F | Search within the current folder or active view |
| Ctrl + K | Open Storage review and search all indexed drives |
| Ctrl + J | Browse local outputs from supported Claude, Codex and Antigravity folders |
| Ctrl + I | Open Ask Branch for local search commands or optional AI explanations |
| Alt + Left / Alt + Up | Return to the previous location or open the parent |
| F5 | Refresh the storage map or chatbot library |

Try **find duplicates**, **show my largest files**, **find .pdf files**, or **find files I haven't opened in 90 days**. Recognized searches run locally. For explanations, choose **Agent** at the top of Ask Branch. Changing agents clears the prior chat and attached sample. Branch remembers your choice.

- **ChatGPT via Codex** uses your signed-in Windows Codex CLI and your allowance.
- **Claude Code** needs a current Claude Code CLI signed into your own account.
- **Ollama** lets you choose an installed model from the Ollama server on this computer.
- **Search only** keeps explanation requests off and needs no AI software.

There is no automatic fallback between agents. Check the send notice before submitting. See [Privacy](PRIVACY.md).

**Inactive** checks access, modification and creation dates. **Old downloads** highlights installers and archives within that list. Windows and other software can update access times, and timestamps can be incomplete. These lists do not predict future use.

The map uses logical sizes and can include cloud metadata. The cleanup scan has narrower coverage. It skips protected and hidden locations, common app data folders, links, placeholders and Google Drive volumes. Only eligible local fixed-drive extras support batch recycling.

## Build and check

Use Windows x64, the .NET 10 SDK and PowerShell. From the repository root run

```powershell
dotnet run --project tests/Checks.csproj -c Release
dotnet run --project src/Branch.csproj -c Release
```

For a portable build, run `./build.ps1` from PowerShell. It runs the synthetic checks and creates `dist/Branch-win-x64.zip` and `dist/SHA256SUMS.txt`. A first build requires access to NuGet for runtime packs. The Windows workflow checks builds without publishing releases.

To publish updates, the maintainer runs `./build.ps1 -SignRelease` in PowerShell 7 with the matching Windows CNG key. Publish `Branch-win-x64.zip`, `Branch-win-x64.sig` and `SHA256SUMS.txt` from that build as assets of a stable GitHub release tagged `vX.Y.Z`. The signing key stays outside the repo. A fork must set its own repository and public key in `src/UpdateEngine.cs` before distributing an independent update channel. Keep the signing account available for future releases. Changing the trusted key requires a transition build signed with the original key or a new manual installation.

The screenshots use fictional paths and sample file sizes. [Release notes](CHANGELOG.md) cover the current version.

## License

Branch is [MIT licensed](LICENSE). Inter is included under the [SIL Open Font License](src/Inter-OFL.txt). The portable package includes separate .NET runtime notices.
