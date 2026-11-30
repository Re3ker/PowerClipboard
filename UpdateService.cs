using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using Microsoft.Win32;

namespace PowerClipboard;

internal sealed record AvailableUpdate(Version Version, string Notes, string? MsiHash, long MsiSize, bool HasZip,
    bool HasSignature)
{
    private string Root => $"https://github.com/Re3ker/PowerClipboard/releases/download/v{Version}";
    internal string SetupUrl => $"{Root}/PowerClipboard-{Version}-Setup-x64.msi";
    internal string SignatureUrl => $"{SetupUrl}.sig";
    internal string ZipUrl => $"{Root}/PowerClipboard-{Version}-win-x64.zip";
    internal string ReleaseUrl => $"https://github.com/Re3ker/PowerClipboard/releases/tag/v{Version}";
}

internal sealed class UpdateService
{
    private static readonly HttpClient Client = CreateClient();
    private static readonly string StatePath = Path.Combine(Settings.Folder, "update-check.json");
    private static readonly string Downloads = Path.Combine(Settings.Folder, "Updates");
    private readonly SemaphoreSlim gate = new(1);
    private static int installing;
    private record CheckState(DateTimeOffset Attempted, AvailableUpdate? Update);
    private CheckState state = Load();

    internal static Version CurrentVersion { get; } = Version.Parse(
        (Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0)).ToString(3));
    internal AvailableUpdate? CachedUpdate => state.Update is { } update && update.Version > CurrentVersion ? update : null;
    internal static bool IsCheckError(Exception error) => error is HttpRequestException or IOException
        or InvalidDataException or JsonException or KeyNotFoundException or InvalidOperationException
        or FormatException or OperationCanceledException;
    internal static bool IsInstalled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\PowerClipboard\Installer");
            return key?.GetValue("InstallFolder") is string folder && Path.IsPathFullyQualified(folder) &&
                string.Equals(Path.GetFullPath(Path.Combine(folder, "PowerClipboard.exe")),
                    Environment.ProcessPath, StringComparison.OrdinalIgnoreCase) &&
                File.Exists(Path.Combine(folder, "PowerClipboard.Update.exe"));
        }
    }

    internal async Task<AvailableUpdate?> CheckAsync(bool automatic, CancellationToken token)
    {
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            var now = DateTimeOffset.UtcNow;
            if (automatic && now - state.Attempted < TimeSpan.FromDays(1))
                return CachedUpdate;

            state = state with { Attempted = now };
            try
            {
                using var response = await Client.GetAsync("https://api.github.com/repos/Re3ker/PowerClipboard/releases/latest", token)
                    .ConfigureAwait(false);
                if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
                {
                    state = state with { Update = null };
                    return null;
                }
                response.EnsureSuccessStatusCode();
                using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false),
                    cancellationToken: token).ConfigureAwait(false);
                state = state with { Update = ParseRelease(json.RootElement, CurrentVersion) };
                return CachedUpdate;
            }
            finally
            {
                try { Settings.WriteJson(StatePath, state); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            }
        }
        finally { gate.Release(); }
    }

    internal static AvailableUpdate? ParseRelease(JsonElement release, Version current)
    {
        var tag = release.GetProperty("tag_name").GetString();
        if (release.GetProperty("draft").GetBoolean() || release.GetProperty("prerelease").GetBoolean() ||
            tag is null || !tag.StartsWith('v') || !Version.TryParse(tag.AsSpan(1), out var version) ||
            version.Build < 0 || version.Revision >= 0 || tag != $"v{version}" || version <= current)
            return null;

        string? hash = null;
        long size = 0;
        bool hasZip = false;
        bool hasSignature = false;
        foreach (var asset in release.GetProperty("assets").EnumerateArray())
        {
            if (asset.GetProperty("state").GetString() != "uploaded")
                continue;
            switch (asset.GetProperty("name").GetString())
            {
                case var name when name == $"PowerClipboard-{version}-Setup-x64.msi":
                    if (asset.TryGetProperty("digest", out var digest) &&
                        digest.GetString() is { } value && value.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) &&
                        UpdateTrust.IsSha256(value[7..]) && asset.GetProperty("size").GetInt64() is > 0 and <= 512 * 1024 * 1024)
                    {
                        hash = value[7..];
                        size = asset.GetProperty("size").GetInt64();
                    }
                    break;
                case var name when name == $"PowerClipboard-{version}-win-x64.zip":
                    hasZip = true;
                    break;
                case var name when name == $"PowerClipboard-{version}-Setup-x64.msi.sig":
                    hasSignature = asset.GetProperty("size").GetInt64() == UpdateTrust.SignatureSize;
                    break;
            }
        }
        var notes = release.TryGetProperty("body", out var body) ? body.GetString() ?? "" : "";
        return new AvailableUpdate(version, notes.Length > 1800 ? notes[..1800] + "…" : notes, hash, size, hasZip,
            hasSignature);
    }

    internal static async Task StartInstallation(AvailableUpdate release, CancellationToken token)
    {
        if (!IsInstalled || !UpdateTrust.HasPublisher || !release.HasSignature ||
            release.MsiHash is null || release.Version <= CurrentVersion)
            throw new InvalidOperationException("Dieses Setup kann nicht direkt installiert werden.");
        if (Interlocked.Exchange(ref installing, 1) != 0)
            throw new InvalidOperationException("Ein Update wird bereits vorbereitet.");

        string directory = Path.Combine(Downloads, Guid.NewGuid().ToString("N"));
        string msi = Path.Combine(directory, "update.msi");
        string helper = Path.Combine(directory, "PowerClipboard.Update.exe");
        try
        {
            Directory.CreateDirectory(directory);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromMinutes(10));
            var download = timeout.Token;
            byte[] signature = await DownloadSignature(release.SignatureUrl, download).ConfigureAwait(false);
            using var response = await Client.GetAsync(release.SetupUrl, HttpCompletionOption.ResponseHeadersRead, download)
                .ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength is { } bytes && bytes != release.MsiSize)
                throw new InvalidDataException("Die Dateigröße stimmt nicht mit dem Release überein.");
            await using (var input = await response.Content.ReadAsStreamAsync(download).ConfigureAwait(false))
            await using (var file = new FileStream(msi, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, useAsync: true))
            {
                byte[] buffer = new byte[65536];
                int count;
                while ((count = await input.ReadAsync(buffer, download).ConfigureAwait(false)) != 0)
                {
                    if (file.Length + count > release.MsiSize)
                        throw new InvalidDataException("Das Setup ist größer als im Release angegeben.");
                    await file.WriteAsync(buffer.AsMemory(0, count), download).ConfigureAwait(false);
                }
                if (file.Length != release.MsiSize)
                    throw new InvalidDataException("Das Setup wurde unvollständig heruntergeladen.");
            }
            await UpdateTrust.CheckPackage(msi, release.Version, release.MsiHash, signature, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            File.Copy(Path.Combine(AppContext.BaseDirectory, "PowerClipboard.Update.exe"), helper);
            var command = new ProcessStartInfo(helper) { UseShellExecute = false };
            command.ArgumentList.Add(Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
            command.ArgumentList.Add(msi);
            command.ArgumentList.Add(release.Version.ToString());
            command.ArgumentList.Add(release.MsiHash);
            command.ArgumentList.Add(Convert.ToBase64String(signature));
            using var process = Process.Start(command) ?? throw new InvalidOperationException("Der Update-Helfer konnte nicht starten.");
        }
        catch
        {
            Interlocked.Exchange(ref installing, 0);
            foreach (string file in new[] { msi, helper })
            {
                try { File.Delete(file); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            throw;
        }
    }

    private static async Task<byte[]> DownloadSignature(string url, CancellationToken token)
    {
        using var response = await Client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token)
            .ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        var payload = new byte[UpdateTrust.SignatureSize + 1];
        if (await stream.ReadAtLeastAsync(payload, payload.Length, false, token)
            .ConfigureAwait(false) != UpdateTrust.SignatureSize)
            throw new InvalidDataException("Die Update-Signatur hat eine ungültige Länge.");
        return payload[..UpdateTrust.SignatureSize];
    }

    private static CheckState Load()
    {
        try { return JsonSerializer.Deserialize<CheckState>(File.ReadAllBytes(StatePath)) ?? new(default, null); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return new(default, null);
        }
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("PowerClipboard-Update");
        return client;
    }
}
