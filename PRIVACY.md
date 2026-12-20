# Privacy and local data

Branch uses the current Windows account and available drive letters. It has no analytics or automatic upload service.

- The map reads names, paths, sizes and timestamps. Disk indexes under `%LOCALAPPDATA%\Branch\Index` and appearance settings under `%LOCALAPPDATA%\Branch` stay on the computer. Indexes contain sensitive metadata. Do not share them.
- Duplicate checks read local file contents, compare samples when appropriate and compute full SHA-256 digests for candidates. Review lists and hashes stay in memory. No file is recycled by scanning or by selecting it.
- Cloud storage providers can contact their services during folder enumeration. Locally synced folders may still appear. A move or recycle action can propagate to other devices.
- Chatbot output browsing looks for supported output folders in the current user's profile. The list can reveal sensitive names and project titles. It does not sign into these services.
- Recognized Ask Branch file commands run locally. The message above the input indicates when a question will use OpenAI through the separately installed Codex CLI. Sending an explanation request shares the question, selected item name and metadata, up to three prior exchanges, and any sample you have chosen to include. Use **Preview** first. Avoid sending sensitive information. Your own account settings, applicable service terms and usage limits apply.
- The CLI runs in read-only, ephemeral mode. Closing a chat clears Branch's conversation for that selection. It cannot recall data already sent.

To clear local indexes, close Branch and remove the index directory. The next launch rebuilds it. Keep personal screenshots, logs, build outputs, private settings, credentials and local caches out of source control. Review the staged diff before publishing.
