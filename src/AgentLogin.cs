using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

internal static class AgentLogin
{
    internal static string CodexPath()
    {
        string vendor = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            @"npm\node_modules\@openai\codex\node_modules\@openai\codex-win32-x64\vendor\x86_64-pc-windows-msvc");
        var paths = new[] {
            Path.Combine(vendor, "bin", "codex.exe"),
            Path.Combine(vendor, "codex", "codex.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), @".local\bin\codex.exe")
        };
        var candidates = paths.Concat((Environment.GetEnvironmentVariable("PATH") ?? "").Split(';')
            .Where(Path.IsPathFullyQualified).Select(p => Path.Combine(p, "codex.exe")));
        return candidates.FirstOrDefault(File.Exists) ?? throw new IOException("Install Codex CLI and choose Agent to sign in with ChatGPT.");
    }

    internal static string Executable(string agent) => agent switch
    {
#if BRANCH_MAC
        Agents.Codex => MacPlatform.Cli("codex"),
        Agents.Claude => MacPlatform.Cli("claude"),
#else
        Agents.Codex => CodexPath(),
        Agents.Claude => Agents.ClaudePath(),
#endif
        _ => throw new ArgumentException("This agent does not use browser sign-in.")
    };

    internal static void CleanEnvironment(ProcessStartInfo psi, string agent)
    {
#if BRANCH_MAC
        psi.Environment["PATH"] = MacPlatform.ToolPath;
#endif
        if (agent == Agents.Claude)
        {
            foreach (var key in psi.Environment.Keys.ToArray())
                if (key.StartsWith("ANTHROPIC_", StringComparison.OrdinalIgnoreCase) || key.StartsWith("CLAUDE_", StringComparison.OrdinalIgnoreCase))
                    psi.Environment.Remove(key);
        }
        else foreach (string key in new[] { "OPENAI_API_KEY", "CODEX_API_KEY", "OPENAI_BASE_URL", "CODEX_THREAD_ID", "CODEX_INTERNAL_ORIGINATOR_OVERRIDE" })
            psi.Environment.Remove(key);
    }

    internal static string[] Arguments(string agent, bool login) => (agent, login) switch
    {
        (Agents.Codex, true) => new[] { "login" },
        (Agents.Codex, false) => new[] { "login", "status" },
        (Agents.Claude, true) => new[] { "auth", "login", "--claudeai" },
        (Agents.Claude, false) => new[] { "auth", "status", "--json" },
        _ => throw new ArgumentException("No cloud account required.")
    };

    internal static bool SignedIn(string agent, int code, string output, string error)
    {
        if (code != 0) return false;
        if (agent == Agents.Codex)
            return (output + "\n" + error).Split('\n').Any(line => line.Trim().StartsWith("Logged in using ChatGPT", StringComparison.OrdinalIgnoreCase)
                || line.Trim().StartsWith("Logged in with ChatGPT", StringComparison.OrdinalIgnoreCase));
        if (agent != Agents.Claude) return false;
        try
        {
            using var response = JsonDocument.Parse(output);
            var root = response.RootElement;
            return root.ValueKind == JsonValueKind.Object &&
                root.TryGetProperty("loggedIn", out var ok) && ok.ValueKind == JsonValueKind.True &&
                root.TryGetProperty("authMethod", out var method) && method.ValueKind == JsonValueKind.String &&
                method.GetString() == "claude.ai";
        }
        catch (JsonException) { return false; }
    }

    // The provider owns browser navigation, callback handling and credential storage.
    // Never interpret login output as a URL or include it in diagnostics.
    internal static async Task<bool> Run(string agent, bool login, CancellationToken ct)
    {
        string executable = Executable(agent);
        var temp = Directory.CreateTempSubdirectory("Branch-signin-");
        try
        {
            var psi = new ProcessStartInfo(executable) {
                WorkingDirectory = temp.FullName, CreateNoWindow = true, UseShellExecute = false,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            CleanEnvironment(psi, agent);
            foreach (var arg in Arguments(agent, login)) psi.ArgumentList.Add(arg);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(login ? TimeSpan.FromMinutes(5) : TimeSpan.FromSeconds(12));
            var token = timeout.Token;
            token.ThrowIfCancellationRequested();
            using var p = Process.Start(psi) ?? throw new IOException();
            // Leave the user's browser running if they cancel the CLI.
            using var kill = token.Register(() => { try { if (!p.HasExited) p.Kill(); } catch { } });
            if (login)
            {
                var discard = Task.WhenAll(p.StandardOutput.BaseStream.CopyToAsync(Stream.Null, token),
                    p.StandardError.BaseStream.CopyToAsync(Stream.Null, token));
                await p.WaitForExitAsync(token);
                await discard;
                if (p.ExitCode != 0) return false;
            }
            else
            {
                p.StandardInput.Close();
                var standard = p.StandardOutput.ReadToEndAsync(token);
                var error = p.StandardError.ReadToEndAsync(token);
                await p.WaitForExitAsync(token);
                return SignedIn(agent, p.ExitCode, await standard, await error);
            }
        }
        finally { try { temp.Delete(false); } catch { } }
        return await Run(agent, false, ct);
    }
}
