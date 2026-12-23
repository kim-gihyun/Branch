using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

static class Agents
{
    public const string Codex = "ChatGPT via Codex", Claude = "Claude Code", Ollama = "Ollama", Search = "Search only";
    static readonly string Preference = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Branch", "agent.txt");
    public static bool IsModel(string name) => name.StartsWith(Ollama + " · ", StringComparison.Ordinal) && name.Length > Ollama.Length + 3 && name.Length < 180 && !name.Any(char.IsControl);
    public static string Load()
    {
        try
        {
            if (!File.Exists(Preference)) return Search;
            var name = File.ReadAllText(Preference);
            if (name == Codex || name == Claude || IsModel(name)) return name;
        }
        catch { }
        return Search;
    }
    public static bool Save(string name)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Preference));
            File.WriteAllText(Preference, name);
            return true;
        }
        catch { return false; }
    }
    static readonly string SetupVersion = Path.Combine(Path.GetDirectoryName(Preference), "setup-version.txt");
    internal static bool SetupDue()
    {
        try { return File.ReadAllText(SetupVersion).Trim() != UpdateEngine.Current.ToString(); }
        catch { return true; }
    }
    internal static void DismissSetup()
    {
        try { Directory.CreateDirectory(Path.GetDirectoryName(SetupVersion)); File.WriteAllText(SetupVersion, UpdateEngine.Current.ToString()); }
        catch { }
    }
    public static string Destination(string name) => name == Codex ? "OpenAI using your Codex allowance" :
        name == Claude ? "Anthropic using your Claude Code account" : "your Ollama server on this PC";

    public static string ClaudePath()
    {
        string local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), @".local\bin\claude.exe");
        string npm = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"npm\node_modules\@anthropic-ai\claude-code\bin\claude.exe");
        var path = new[] { local, npm }.Concat((Environment.GetEnvironmentVariable("PATH") ?? "").Split(';')
            .Where(Path.IsPathFullyQualified).Select(p => Path.Combine(p, "claude.exe"))).FirstOrDefault(File.Exists);
        return path ?? throw new IOException("Install Claude Code for Windows and sign in, then try again.");
    }
    public static void ConfigureClaude(ProcessStartInfo psi)
    {
        AgentLogin.CleanEnvironment(psi, Claude);
        foreach (var arg in new[] { "-p", "--output-format", "json", "--tools", "", "--strict-mcp-config", "--safe-mode", "--disable-slash-commands", "--no-session-persistence" })
            psi.ArgumentList.Add(arg);
    }
    public static string ParseClaude(string text)
    {
        using var json = JsonDocument.Parse(text);
        var root = json.RootElement;
        if (root.TryGetProperty("is_error", out var error) && error.GetBoolean()) return null;
        return root.TryGetProperty("result", out var result) ? result.GetString() : null;
    }

    static readonly HttpClient Loopback = new(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false })
    {
        BaseAddress = new Uri("http://127.0.0.1:11434/api/"), Timeout = TimeSpan.FromMinutes(3), MaxResponseContentBufferSize = 4194304
    };
    public static async Task<string[]> Models(CancellationToken token)
    {
        using var response = await Loopback.GetAsync("tags", token);
        response.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        return doc.RootElement.GetProperty("models").EnumerateArray()
            .Where(m => !m.TryGetProperty("remote_host", out _) && !m.TryGetProperty("remote_model", out _))
            .Select(m => m.GetProperty("name").GetString()).Where(n => !string.IsNullOrEmpty(n) &&
                !n.Contains("cloud", StringComparison.OrdinalIgnoreCase) && IsModel(Ollama + " · " + n)).ToArray();
    }
    public static async Task<string> Explain(string agent, string input, CancellationToken token)
    {
        if (!IsModel(agent)) throw new IOException("Choose an explanation agent first.");
        string model = agent[(Ollama.Length + 3)..];
        if (!(await Models(token)).Contains(model)) throw new IOException("Choose an installed Ollama model in the agent menu.");
        using var details = await Loopback.PostAsJsonAsync("show", new { model }, token);
        details.EnsureSuccessStatusCode();
        using var meta = JsonDocument.Parse(await details.Content.ReadAsByteArrayAsync(token));
        if (meta.RootElement.TryGetProperty("remote_host", out _) || meta.RootElement.TryGetProperty("remote_model", out _))
            throw new IOException("Choose a local Ollama model.");
        using var response = await Loopback.PostAsJsonAsync("chat", new { model, stream = false, messages = new[] { new { role = "user", content = input } } }, token);
        response.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        string answer = doc.RootElement.GetProperty("message").GetProperty("content").GetString();
        if (string.IsNullOrWhiteSpace(answer)) throw new IOException("Ollama returned an empty reply. Try another model.");
        return answer.Trim();
    }
}
