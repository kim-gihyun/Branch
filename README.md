# Branch

A Windows storage explorer that maps folders by size, finds duplicate files and shows exactly which copies you would keep. The storage tools run locally without an account.

![Storage review with three extra copies selected in a fictional library](docs/preview.png)

## Run on Windows x64

1. Download **Branch-win-x64.zip** from the repository's Releases page. The source archive is for development.
2. Extract the zip and open **Branch.exe** as a normal user. The portable build includes the .NET desktop runtime. The executable has no Windows Authenticode certificate.
3. Wait for the first index to finish. On later launches, Branch opens the cached map while refreshing the index.

To check a downloaded release, run `Get-FileHash .\Branch-win-x64.zip -Algorithm SHA256` in PowerShell and compare the result with the release's `SHA256SUMS.txt`.

## Updates

Starting with v1.1.1, automatic updates are on by default unless you have saved a different preference. Branch checks GitHub at launch and every 24 hours while open. To opt out, uncheck **Updates → Automatic updates**. **Check now** downloads a newer release once without changing this setting.

If you have v1.0.0, download the portable build once. If you have v1.1.0 with automatic updates off, choose **Updates → Check now** and reopen Branch. An explicit opt-out stays in effect after upgrading.

Branch verifies the publisher signature over the version and executable digest before accepting an update. Close and reopen the portable app to use the new release. Keep launching the same shortcut.

If a download fails, keep using your current copy. Cached releases stay under `%LOCALAPPDATA%\Branch\Updates`. To revert to the original portable build, turn off automatic checks, close Branch and clear the cached versions. Source builds do not redirect to cached versions when launched through the .NET SDK.

## Review duplicates

Press **Ctrl + K** and choose **Scan this PC**. The default minimum size is 1 MB. Choose **All sizes** to include smaller nonempty files.

1. In **Extra copies**, check individual files or use **Select all**. The highlighted row controls file details. Only checked rows go into a batch.
2. Choose **Review**. Each group starts with the full path of the copy Branch will keep. The proposed keeper favors locations outside Downloads, then more recent access and shorter paths. Unchecked files stay where they are.
3. Check every path. **Cancel** closes the review without changing any files. Choose **Recycle** only when the list is correct.

![Confirmation showing the keep and recycle paths for two fictional groups](docs/confirm.png)

Branch rechecks every listed file against its full SHA-256 digest before submitting a batch to the Windows Recycle Bin. A mismatch, missing file, unsupported link or failed check stops the batch before submission. Windows can interrupt a batch after submission, so check the result and rescan. Cancel any Windows offer to permanently delete files.

Equal content does not make two paths interchangeable. Software may need both. Keep backups and check sync settings before removing anything. The estimated space uses allocated file size. Recycling alone does not free that space until the bin is emptied.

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
