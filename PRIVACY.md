# Privacy and local data

## Project and file comparisons

Projects groups names and folder paths in memory. Projects and File DNA can reuse a recent catalog for two minutes. The current window keeps its results until you refresh or close it. These tools look across accessible local fixed drives on Windows and Home on macOS, even when opened from a subfolder.

File DNA reads files of matching sizes to verify copies locally. It may compare excerpts of the selected file and up to 250 nearby or similarly named text, code and supported Office files of up to 4 MB each. Filename references and word overlap are heuristic. These comparisons, project groups and cleanup plans stay on the computer. Access times can change when the operating system reads files. A sync provider may process local reads or changes.

## Mac preview

Branch reads metadata under the selected folder and holds the working tree in memory. It starts in Home. macOS can restrict access or prompt for folder permissions. Branch can reveal files in Finder and only requests a move to Trash after confirmation. Duplicate checks read eligible file contents locally. Synced folders may connect to their provider. Local preferences include the selected agent, setup version and update setting. GitHub receives standard connection information and the app version during optional update checks. The agent setup and cloud account disclosures below also apply on Mac. Mac explanations share the displayed name, size, count, question and up to three prior exchanges. The Mac chat does not include text excerpts.

## Windows

Branch uses the current Windows account and available drive letters. It has no analytics or automatic upload service.

- The map reads names, paths, sizes and timestamps. Disk indexes under `%LOCALAPPDATA%\Branch\Index` and appearance settings under `%LOCALAPPDATA%\Branch` stay on the computer. Indexes contain sensitive metadata. Do not share them.
- Duplicate checks read local file contents, compare samples when appropriate and compute full SHA-256 digests for candidates. Review lists stay in memory. A bounded local cache at %LOCALAPPDATA%\Branch\digests-v1.bin holds file fingerprints and hashes to speed up rescans. It contains no file paths or contents. Treat it as private. You can clear it with the app closed. Every selected duplicate and keeper is fully rechecked before recycling. No file is recycled by scanning or by selecting it.
- Cloud storage providers can contact their services during folder enumeration. Locally synced folders may still appear. A move or recycle action can propagate to other devices.
- Chatbot output browsing looks for supported output folders in the current user's profile. The list can reveal sensitive names and project titles. It does not sign into these services.
- Recognized Ask Branch file commands run locally. The message above the input indicates which service will receive a question. Sending an explanation request shares the question, selected item name and metadata, up to three prior exchanges, and any sample you have chosen to include. Use **Preview** first. Avoid sending sensitive information. Your own account settings, applicable service terms and usage limits apply.
- Agent setup checks the sign-in status of installed Codex and Claude Code CLIs. Choosing Sign in or Switch account asks the CLI to start its browser flow. The provider and CLI handle credentials. Branch stores the agent name and last setup version locally, without copying login tokens or account emails. Changing the CLI session can affect other tools that share it. A status check also runs before cloud questions.
- Codex and Claude Code run in temporary working directories with tool restrictions. Your own CLI sign-in and provider policies apply. Ollama requests go to the loopback server at 127.0.0.1 on port 11434. Use a trusted server and a locally installed model. Search only disables explanations. Branch remembers the agent or model name in agent.txt. Switching agents resets the chat and sample. Clearing a chat cannot recall data already sent.
- Starting with v1.1.1, automatic updates are on by default and respect saved opt-outs. Branch checks at startup and every 24 hours while open. Uncheck **Updates → Automatic updates** to disable background checks. Both automatic checks and **Check now** contact GitHub for public release metadata and assets, sharing ordinary connection data such as IP address and Branch version. Branch does not send your file index or questions in these requests. The update preference and verified binaries are kept under %LOCALAPPDATA%\Branch\Updates. Turning off checks keeps already downloaded versions.

To clear local indexes, close Branch and remove the index directory. The next launch rebuilds it. Keep personal screenshots, logs, build outputs, private settings, credentials and local caches out of source control. Review the staged diff before publishing.
