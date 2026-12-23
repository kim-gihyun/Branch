using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

internal static class UpdateEngine
{
    const string Repo = "kim-gihyun/Branch";
    const string PublicKey = "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAE93qbwPh47CcPcr3fw3i4QwMhT8J8uf+jFhQzaMSFbafBicK2UxHeglQxReSIXhyz2U4HS2v4l1YtWVovjgEETw==";
    const string Signature = "Branch-win-x64.sig";
    const int MaxSize = 256 * 1024 * 1024;
    static readonly string Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Branch", "Updates");
    static string Preference => Path.Combine(Root, "automatic.txt");
    public static readonly Version Current = Version.Parse(Assembly.GetExecutingAssembly().GetName().Version.ToString(3));
    public static bool Automatic
    {
        get => ReadAutomatic(Preference);
        set { Directory.CreateDirectory(Root); File.WriteAllText(Preference, value ? "on" : "off"); }
    }
    internal static bool ReadAutomatic(string path)
    {
        // Only a missing preference means first use. Respect opt-outs even if the file is inaccessible.
        try { return File.ReadAllText(path).Trim() == "on"; }
        catch (FileNotFoundException) { return true; }
        catch (DirectoryNotFoundException) { return true; }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
        catch (System.Security.SecurityException) { return false; }
    }
    internal static Version ParseTag(string tag)
    {
        if (tag == null || !tag.StartsWith('v') || !Version.TryParse(tag.AsSpan(1), out var v) ||
            v.Build < 0 || v.Revision >= 0 || tag != "v" + v) return null;
        return v;
    }
    internal static bool Verify(Stream exe, Version version, string signature)
    {
        using var key = ECDsa.Create();
        key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(PublicKey), out _);
        var hash = Convert.ToHexStringLower(SHA256.HashData(exe));
        var data = Encoding.ASCII.GetBytes($"Branch-win-x64\n{version}\n{hash}\n");
        return key.VerifyData(data, Convert.FromBase64String(signature), HashAlgorithmName.SHA256);
    }
    static FileStream OpenVerified(string folder, Version v)
    {
        string path = Path.Combine(folder, "Branch.exe"), sig = Path.Combine(folder, Signature);
        if (new FileInfo(sig).Length > 256 || new FileInfo(path).Length > MaxSize) throw new InvalidDataException();
        var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            if (!Verify(file, v, File.ReadAllText(sig))) throw new InvalidDataException();
            var info = FileVersionInfo.GetVersionInfo(path);
            if (new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart) != v) throw new InvalidDataException();
            return file;
        }
        catch { file.Dispose(); throw; }
    }
    // Publish a tiny marker last. Windows may lock a directory containing a recently scanned executable.
    static IEnumerable<(string Folder, Version Version)> Cached()
    {
        if (!Directory.Exists(Root)) yield break;
        foreach (var folder in Directory.EnumerateDirectories(Root, "v*"))
        {
            string[] parts = Path.GetFileName(folder).Split('-');
            if (parts.Length != 2 || !Guid.TryParseExact(parts[1], "N", out _) || !File.Exists(Path.Combine(folder, "ready"))) continue;
            var version = ParseTag(parts[0]);
            if (version != null && version > Current) yield return (folder, version);
        }
    }
    public static bool LaunchCached(Version requested = null)
    {
        try
        {
            if (!Directory.Exists(Root) || (requested == null && !string.IsNullOrEmpty(Assembly.GetExecutingAssembly().Location))) return false;
            foreach (var (folder, v) in Cached().OrderByDescending(item => item.Version))
            {
                try
                {
                    if (requested != null && v != requested) continue;
                    using var file = OpenVerified(folder, v);
                    var psi = new ProcessStartInfo(file.Name) { UseShellExecute = false };
                    if (requested == null) foreach (var arg in Environment.GetCommandLineArgs().Skip(1)) psi.ArgumentList.Add(arg);
                    using var process = Process.Start(psi);
                    if (process != null) return true;
                }
                catch { /* Ignore a damaged cache and keep the portable app usable. */ }
            }
        }
        catch { }
        return false;
    }

    public static async Task<Version> Fetch(CancellationToken ct)
    {
        using var client = new HttpClient { MaxResponseContentBufferSize = 1024 * 1024, Timeout = TimeSpan.FromSeconds(30) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"Branch/{Current}");
        using var release = JsonDocument.Parse(await client.GetByteArrayAsync($"https://api.github.com/repos/{Repo}/releases/latest", ct));
        var json = release.RootElement;
        var v = ParseTag(json.GetProperty("tag_name").GetString());
        if (v == null || json.GetProperty("prerelease").GetBoolean() || json.GetProperty("draft").GetBoolean()) throw new InvalidDataException();
        if (v <= Current) return null;
        foreach (var entry in Cached().Where(item => item.Version == v))
        {
            try { using var existing = OpenVerified(entry.Folder, v); return v; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or FormatException or CryptographicException) { }
        }
        string url = $"https://github.com/{Repo}/releases/download/v{v}/";
        var signature = await client.GetStringAsync(url + Signature, ct);
        if (signature.Length > 256 || Convert.FromBase64String(signature).Length != 64) throw new InvalidDataException();
        Directory.CreateDirectory(Root);
        string local = Path.Combine(Root, "v" + v + "-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(local);
        string bundle = Path.Combine(local, "bundle.zip");
        bool published = false;
        try
        {
            using (var response = await client.GetAsync(url + "Branch-win-x64.zip", HttpCompletionOption.ResponseHeadersRead, ct))
            {
                response.EnsureSuccessStatusCode();
                if (response.Content.Headers.ContentLength > MaxSize) throw new InvalidDataException();
                using var input = await response.Content.ReadAsStreamAsync(ct);
                using var output = File.Open(bundle, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                await CopyBounded(input, output, ct);
            }
            using (var zip = ZipFile.OpenRead(bundle))
            {
                var exe = zip.Entries.Single(e => e.FullName == "Branch.exe");
                if (exe.Length > MaxSize) throw new InvalidDataException();
                using var input = exe.Open();
                using var output = File.Open(Path.Combine(local, "Branch.exe"), FileMode.CreateNew, FileAccess.Write, FileShare.None);
                await CopyBounded(input, output, ct);
            }
            File.WriteAllText(Path.Combine(local, Signature), signature);
            using (OpenVerified(local, v)) { }
            ct.ThrowIfCancellationRequested();
            using (File.Open(Path.Combine(local, "ready"), FileMode.CreateNew, FileAccess.Write, FileShare.None)) { }
            published = true;
            return v;
        }
        finally
        {
            try { File.Delete(bundle); } catch { }
            if (!published) try { File.Delete(Path.Combine(local, "Branch.exe")); File.Delete(Path.Combine(local, Signature)); Directory.Delete(local); } catch { }
        }
    }
    static async Task CopyBounded(Stream input, Stream output, CancellationToken ct)
    {
        var buffer = new byte[81920];
        int n;
        while ((n = await input.ReadAsync(buffer, ct)) > 0)
        {
            if (output.Position + n > MaxSize) throw new InvalidDataException();
            await output.WriteAsync(buffer.AsMemory(0, n), ct);
        }
    }
}
