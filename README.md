# Branch

A Windows storage explorer that maps folders by size, finds duplicate files and shows exactly which copies you would keep. The storage tools run locally without an account.

![Storage review with three extra copies selected in a fictional library](docs/preview.png)

## Run on Windows x64

1. Download **Branch-win-x64.zip** from the repository's Releases page. The source archive is for development.
2. Extract the zip and open **Branch.exe** as a normal user. The portable build includes the .NET desktop runtime. It is unsigned.
3. Wait for the first index to finish. On later launches, Branch opens the cached map while refreshing the index.

To check a downloaded release, run `Get-FileHash .\Branch-win-x64.zip -Algorithm SHA256` in PowerShell and compare the result with the release's `SHA256SUMS.txt`.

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
| Ctrl + I | Open Ask Branch for local search commands or optional ChatGPT explanations |
| Alt + Left / Alt + Up | Return to the previous location or open the parent |
| F5 | Refresh the storage map or chatbot library |

Try **find duplicates**, **show my largest files**, **find .pdf files**, or **find files I haven't opened in 90 days**. Recognized searches run locally. Other questions require a separately installed Codex CLI signed in with your own account. Check the send notice before submitting. See [Privacy](PRIVACY.md).

**Inactive** checks access, modification and creation dates. **Old downloads** highlights installers and archives within that list. Windows and other software can update access times, and timestamps can be incomplete. These lists do not predict future use.

The map uses logical sizes and can include cloud metadata. The cleanup scan has narrower coverage. It skips protected and hidden locations, common app data folders, links, placeholders and Google Drive volumes. Only eligible local fixed-drive extras support batch recycling.

## Build and check

Use Windows x64, the .NET 10 SDK and PowerShell. From the repository root run

```powershell
dotnet run --project tests/Checks.csproj -c Release
dotnet run --project src/Branch.csproj -c Release
```

For a portable build, run `./build.ps1` from PowerShell. It runs the synthetic checks and creates `dist/Branch-win-x64.zip` and `dist/SHA256SUMS.txt`. A first build requires access to NuGet for runtime packs. The Windows workflow checks builds without publishing releases.

The screenshots use fictional paths and sample file sizes. [Release notes](CHANGELOG.md) cover the current version.

## License

Branch is [MIT licensed](LICENSE). Inter is included under the [SIL Open Font License](src/Inter-OFL.txt). The portable package includes separate .NET runtime notices.
