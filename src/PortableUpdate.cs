using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

namespace Vigie;

internal static class PortableUpdate
{
    private const string Channel = "canal-ia.txt";
    private const string Executable = "Difew Overlay.exe";
    private const string Manifest = "manifest.json";
    private const long MaximumSize = 250 * 1024 * 1024;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed record SignedRelease(string Payload, string Signature);
    private sealed record Release(string Version, string Url, string Sha256, long Size);

    internal static async Task<bool> Schedule(string executable, Action? downloading = null)
    {
        string folder = Path.GetDirectoryName(executable)!;
        if (!Path.GetFileName(executable).Equals(Executable, StringComparison.OrdinalIgnoreCase) ||
            !File.Exists(Path.Combine(folder, Channel))) return false;
        string? staging = null;
        try
        {
            ClearPending(folder);
            string channel = (await File.ReadAllTextAsync(Path.Combine(folder, Channel))).Trim();
            if (!ReadAddress(channel, out var address)) return false;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
            using var response = await GetReleaseFile(client, address, timeout.Token);
            response.EnsureSuccessStatusCode();
            using var envelope = new MemoryStream();
            await Download(response, envelope, 16 * 1024, timeout.Token);
            var manifest = envelope.ToArray();
            var release = Verify(manifest);
            var local = Version.Parse(FileVersionInfo.GetVersionInfo(executable).ProductVersion!);
            if (Version.Parse(release.Version) <= local) return false;
            if (!ReadAddress(release.Url, out var binary)) return false;
            downloading?.Invoke();
            using var transfer = new CancellationTokenSource(TimeSpan.FromMinutes(3));
            staging = Path.Combine(folder, ".mise-a-jour-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(staging);
            var candidate = Path.Combine(staging, Executable);
            using var package = await GetReleaseFile(client, binary, transfer.Token);
            package.EnsureSuccessStatusCode();
            await using (var file = File.Create(candidate))
                await Download(package, file, release.Size, transfer.Token);
            CheckBinary(candidate, release);
            await File.WriteAllBytesAsync(Path.Combine(staging, Manifest), manifest, transfer.Token);
            Launch(candidate, "--installer-maj-ia", Environment.ProcessId.ToString());
            return true;
        }
        catch (Exception error) when (Recoverable(error))
        {
            Trace.TraceWarning("Mise à jour IA : {0}", error.Message);
            if (staging is not null) RemoveStageFiles(staging);
            return false;
        }
    }

    internal static int Install(string candidate, int previousProcess)
    {
        string staging = Path.GetDirectoryName(candidate)!;
        if (!Path.GetFileName(staging).StartsWith(".mise-a-jour-", StringComparison.Ordinal) ||
            Path.GetFileName(candidate) != Executable) return 1;
        string target = Path.Combine(Path.GetDirectoryName(staging)!, Executable);
        string replacement = Path.Combine(staging, "remplacement.bin");
        bool verified = false;
        try
        {
            string manifest = Path.Combine(staging, Manifest);
            if (IsReparsePoint(staging) || IsReparsePoint(candidate) || IsReparsePoint(target) || IsReparsePoint(manifest) ||
                new FileInfo(manifest).Length is <= 0 or > 16 * 1024)
                throw new InvalidDataException("Emplacement ou manifeste de mise à jour inattendu.");
            var release = Verify(File.ReadAllBytes(manifest));
            CheckBinary(candidate, release);
            verified = true;
            try
            {
                using var running = Process.GetProcessById(previousProcess);
                if (!running.WaitForExit(6000)) return 1;
            }
            catch (ArgumentException) { }
            if (Version.Parse(FileVersionInfo.GetVersionInfo(target).ProductVersion!) < Version.Parse(release.Version))
            {
                ClosePreviousCollector(target);
                File.Copy(candidate, replacement);
                File.Replace(replacement, target, Path.Combine(staging, "precedent.bin"));
            }
            Launch(target, "--sans-maj-ia");
            return 0;
        }
        catch (Exception error) when (Recoverable(error))
        {
            Trace.TraceWarning("Installation de la mise à jour IA : {0}", error.Message);
            try { if (verified && File.Exists(target) && !IsReparsePoint(target)) Launch(target, "--sans-maj-ia"); }
            catch (Exception launchError) when (Recoverable(launchError)) { }
            return 1;
        }
    }

    private static bool IsReparsePoint(string path) => (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;

    private static void ClosePreviousCollector(string target)
    {
        var oldCollector = Path.Combine(Path.GetDirectoryName(target)!, "Collecteur-IA.exe");
        foreach (var executable in new[] { target, oldCollector })
        foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(executable)))
        {
            using (process)
            {
                if (process.Id == Environment.ProcessId || process.HasExited ||
                    process.MainWindowTitle != LearningCapture.WindowTitle) continue;
                string? path;
                try { path = process.MainModule?.FileName; }
                catch (Exception error) when (error is InvalidOperationException or Win32Exception) { continue; }
                if (!string.Equals(path, executable, StringComparison.OrdinalIgnoreCase)) continue;
                if (!process.CloseMainWindow() && process.HasExited) continue;
                if (!process.WaitForExit(6000))
                    throw new IOException("Fermez la fenêtre du collecteur IA avant de relancer la mise à jour.");
            }
        }
    }

    internal static void ClearPending(string folder)
    {
        if (!Directory.Exists(folder)) return;
        foreach (var staging in Directory.EnumerateDirectories(folder, ".mise-a-jour-*"))
        {
            if ((File.GetAttributes(staging) & FileAttributes.ReparsePoint) != 0 ||
                Directory.GetLastWriteTimeUtc(staging) > DateTime.UtcNow.AddDays(-1)) continue;
            RemoveStageFiles(staging);
        }
    }

    private static bool Recoverable(Exception error) => error is IOException or InvalidDataException or UnauthorizedAccessException or
        HttpRequestException or OperationCanceledException or JsonException or CryptographicException or
        ArgumentException or FormatException or InvalidOperationException or Win32Exception;

    private static Release Verify(byte[] manifest)
    {
        var signed = JsonSerializer.Deserialize<SignedRelease>(manifest, Json) ?? throw new InvalidDataException("Manifeste absent.");
        var payload = Convert.FromBase64String(signed.Payload);
        using var key = RSA.Create();
        using var resource = Assembly.GetExecutingAssembly().GetManifestResourceStream("Vigie.IaUpdatePublic")
            ?? throw new InvalidDataException("Clé de mise à jour absente.");
        using var reader = new StreamReader(resource);
        key.ImportFromPem(reader.ReadToEnd());
        if (!key.VerifyData(payload, Convert.FromBase64String(signed.Signature), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))
            throw new InvalidDataException("Signature de mise à jour invalide.");
        var release = JsonSerializer.Deserialize<Release>(payload, Json) ?? throw new InvalidDataException("Version absente.");
        if (!Version.TryParse(release.Version, out _) || release.Size is <= 0 or > MaximumSize ||
            release.Sha256?.Length != 64 || !ReadAddress(release.Url, out _))
            throw new InvalidDataException("Version ou paquet invalide.");
        return release;
    }

    private static void CheckBinary(string file, Release release)
    {
        using var payload = File.OpenRead(file);
        if (payload.Length != release.Size ||
            !Convert.ToHexString(SHA256.HashData(payload)).Equals(release.Sha256, StringComparison.OrdinalIgnoreCase) ||
            !Version.TryParse(FileVersionInfo.GetVersionInfo(file).ProductVersion, out var actual) ||
            actual != Version.Parse(release.Version))
            throw new InvalidDataException("Le fichier ne correspond pas à la version signée.");
    }

    private static async Task<HttpResponseMessage> GetReleaseFile(HttpClient client, Uri address, CancellationToken token)
    {
        for (int hop = 0; hop <= 6; hop++)
        {
            var response = await client.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, token);
            if ((int)response.StatusCode is not (301 or 302 or 303 or 307 or 308)) return response;
            using (response)
            {
                if (response.Headers.Location is not { } location || !Uri.TryCreate(address, location, out var next) ||
                    !ReadAddress(next.AbsoluteUri, out _) ||
                    address.Scheme == "https" && next.Scheme != "https")
                    throw new InvalidDataException("Redirection de mise à jour non valide.");
                address = next;
            }
        }
        throw new InvalidDataException("Trop de redirections lors de la mise à jour.");
    }

    private static async Task Download(HttpResponseMessage response, Stream output, long maxSize, CancellationToken token)
    {
        if (response.Content.Headers.ContentLength > maxSize) throw new InvalidDataException("Fichier trop volumineux.");
        await using var input = await response.Content.ReadAsStreamAsync(token);
        byte[] buffer = new byte[65536];
        long total = 0;
        int read;
        while ((read = await input.ReadAsync(buffer, token)) > 0)
        {
            total += read;
            if (total > maxSize) throw new InvalidDataException("Fichier trop volumineux.");
            await output.WriteAsync(buffer.AsMemory(0, read), token);
        }
    }

    private static bool ReadAddress(string? text, out Uri address)
    {
        if (Uri.TryCreate(text, UriKind.Absolute, out var parsed) &&
            (parsed.Scheme == "https" || parsed.Scheme == "http" && parsed.IsLoopback) &&
            string.IsNullOrEmpty(parsed.UserInfo))
        {
            address = parsed;
            return true;
        }
        address = null!;
        return false;
    }

    private static void Launch(string executable, params string[] arguments)
    {
        var start = new ProcessStartInfo(executable) { UseShellExecute = false };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var child = Process.Start(start) ?? throw new IOException("Exécutable indisponible.");
    }

    private static void RemoveStageFiles(string staging)
    {
        try
        {
            foreach (var name in new[] { Manifest, Executable, "precedent.bin", "remplacement.bin" })
                File.Delete(Path.Combine(staging, name));
            Directory.Delete(staging);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }
}
