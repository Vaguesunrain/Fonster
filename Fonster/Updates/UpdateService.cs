using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Fonster.Updates;

internal sealed class UpdateService
{
    public const string RepositoryUrl = "https://github.com/Vaguesunrain/Fonster";
    private const string AppAsset = "Fonster-app-win-x64.zip";
    private const string EngineAsset = "Fonster-libmpv-win-x64.zip";
    private const string FullAsset = "Fonster-win-x64.zip";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };

    private readonly string _root;
    private readonly string _slot;
    private readonly string _slotId;

    private UpdateService(string root, string slot, string slotId, InstalledVersion current)
    {
        _root = root;
        _slot = slot;
        _slotId = slotId;
        Current = current;
    }

    public InstalledVersion Current { get; }

    public PreparedUpdate? FindPrepared()
    {
        try
        {
            var pending = UpdateLayout.ReadJson<PreparedUpdate>(Path.Combine(_slot, UpdateLayout.PendingFile));
            if (!Guid.TryParseExact(pending.Slot, "N", out _) ||
                !UpdateLayout.TryParseVersion(pending.Version, out var version) || version <= Version.Parse(Current.Version))
                return null;

            var candidate = UpdateLayout.GetSlot(_root, pending.Slot);
            return UpdateLayout.ReadVersion(candidate).Version == pending.Version ? pending : null;
        }
        catch (Exception error) when (IsUpdateError(error)) { return null; }
    }

    public static UpdateService? FindInstalled()
    {
        if (!OperatingSystem.IsWindows() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
            return null;

        var slot = new DirectoryInfo(AppContext.BaseDirectory);
        if (slot.Parent is not { Name: UpdateLayout.VersionsDirectory, Parent: { } root } ||
            !File.Exists(Path.Combine(root.FullName, UpdateLayout.InstallFile)) ||
            !File.Exists(Path.Combine(root.FullName, UpdateLayout.LauncherFile)))
            return null;

        try
        {
            if (!Path.GetFullPath(UpdateLayout.GetSlot(root.FullName, slot.Name)).Equals(
                    Path.TrimEndingDirectorySeparator(slot.FullName), StringComparison.OrdinalIgnoreCase) ||
                slot.Attributes.HasFlag(FileAttributes.ReparsePoint) ||
                slot.Parent.Attributes.HasFlag(FileAttributes.ReparsePoint))
                return null;

            return new UpdateService(root.FullName, slot.FullName, slot.Name, UpdateLayout.ReadVersion(slot.FullName));
        }
        catch (Exception error) when (IsUpdateError(error)) { return null; }
    }

    public async Task<ReleaseManifest?> GetLatestAsync()
    {
        using var response = await Http.GetAsync(RepositoryUrl + "/releases/latest/download/update.json")
            .ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
            throw new FileNotFoundException("The latest GitHub release has no update manifest.");

        response.EnsureSuccessStatusCode();
        var release = await response.Content.ReadFromJsonAsync<ReleaseManifest>().ConfigureAwait(false);
        if (release is null || !UpdateLayout.TryParseVersion(release.Version, out var version) ||
            !UpdateLayout.IsHash(release.AppHash) || !UpdateLayout.IsHash(release.EngineHash) ||
            !UpdateLayout.IsHash(release.FullHash))
            throw new InvalidDataException("Invalid Fonster release manifest.");

        return version > Version.Parse(Current.Version) ? release : null;
    }

    public async Task<PreparedUpdate> PrepareAsync(ReleaseManifest release)
    {
        using var updateLock = new FileStream(Path.Combine(_slot, UpdateLayout.LockFile),
            FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        if (FindPrepared() is { } prepared) return prepared;

        // Keep downloads and extracted binaries off the active version directory.
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        try
        {
            return await StageAsync(release, fullPackage: false, timeout.Token).ConfigureAwait(false);
        }
        catch (Exception error) when (IsUpdateError(error) && !timeout.IsCancellationRequested)
        {
            return await StageAsync(release, fullPackage: true, timeout.Token).ConfigureAwait(false);
        }
    }

    private async Task<PreparedUpdate> StageAsync(ReleaseManifest release, bool fullPackage, CancellationToken cancellation)
    {
        var candidate = Guid.NewGuid().ToString("N");
        var slot = UpdateLayout.GetSlot(_root, candidate);
        Directory.CreateDirectory(slot);
        try
        {
            if (fullPackage)
            {
                string prefix = $"Fonster/{UpdateLayout.VersionsDirectory}/{release.Version}/";
                await ExtractAsync(release, FullAsset, release.FullHash, slot, prefix, null, cancellation)
                    .ConfigureAwait(false);
            }
            else
            {
                await StageComponentAsync(release, slot, AppAsset, Current.AppHash, release.AppHash,
                    isEngine: false, cancellation).ConfigureAwait(false);
                await StageComponentAsync(release, slot, EngineAsset, Current.EngineHash, release.EngineHash,
                    isEngine: true, cancellation).ConfigureAwait(false);
            }

            if (!File.Exists(Path.Combine(slot, UpdateLayout.LauncherFile)) ||
                !File.Exists(Path.Combine(slot, "Libs", "libmpv-2.dll")))
                throw new InvalidDataException("The Fonster update is missing its app or playback engine.");

            UpdateLayout.WriteJson(Path.Combine(slot, UpdateLayout.VersionFile),
                new InstalledVersion(release.Version, release.AppHash, release.EngineHash));
            var pending = new PreparedUpdate(candidate, release.Version);
            UpdateLayout.WriteJson(Path.Combine(_slot, UpdateLayout.PendingFile), pending);
            return pending;
        }
        catch
        {
            UpdateLayout.TryDeleteSlot(_root, candidate);
            throw;
        }
    }

    private async Task StageComponentAsync(ReleaseManifest release, string slot, string asset, string currentHash,
        string targetHash, bool isEngine, CancellationToken cancellation)
    {
        if (!HashesMatch(currentHash, targetHash))
        {
            await ExtractAsync(release, asset, targetHash, slot, null, isEngine, cancellation)
                .ConfigureAwait(false);
            return;
        }

        var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint };
        foreach (var file in Directory.EnumerateFiles(_slot, "*", options))
        {
            cancellation.ThrowIfCancellationRequested();
            var relative = Path.GetRelativePath(_slot, file).Replace('\\', '/');
            if (IsMetadata(relative) || IsEngineFile(relative) != isEngine) continue;

            var target = GetTarget(slot, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
    }

    private static async Task ExtractAsync(ReleaseManifest release, string asset, string expectedHash, string slot,
        string? prefix, bool? isEngine, CancellationToken cancellation)
    {
        var temporary = Path.Combine(slot, ".download-" + Guid.NewGuid().ToString("N"));
        try
        {
            var url = $"{RepositoryUrl}/releases/download/v{release.Version}/{asset}";
            using var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellation)
                .ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            await using var download = new FileStream(temporary, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
            await response.Content.CopyToAsync(download, cancellation).ConfigureAwait(false);
            download.Position = 0;
            var digest = Convert.ToHexString(await SHA256.HashDataAsync(download, cancellation).ConfigureAwait(false));
            if (!HashesMatch(digest, expectedHash))
                throw new InvalidDataException($"SHA-256 mismatch for {asset}.");

            download.Position = 0;
            using var archive = new ZipArchive(download, ZipArchiveMode.Read, leaveOpen: true);
            foreach (var entry in archive.Entries)
            {
                cancellation.ThrowIfCancellationRequested();
                string relative = entry.FullName.Replace('\\', '/');
                if (prefix is not null)
                {
                    if (!relative.StartsWith(prefix, StringComparison.Ordinal)) continue;
                    relative = relative[prefix.Length..];
                }

                if (entry.Name.Length == 0 || IsMetadata(relative)) continue;
                if (isEngine.HasValue && IsEngineFile(relative) != isEngine.Value)
                    throw new InvalidDataException($"File in the wrong Fonster component: {relative}");

                var target = GetTarget(slot, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                using var input = entry.Open();
                await using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                await input.CopyToAsync(output, cancellation).ConfigureAwait(false);
            }
        }
        finally
        {
            UpdateLayout.TryDeleteFile(temporary);
        }
    }

    private static string GetTarget(string slot, string relative)
    {
        foreach (var part in relative.Split('/'))
        {
            if (part is "" or "." or ".." || part.EndsWith('.') || part.EndsWith(' ') ||
                part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                throw new InvalidDataException("Invalid path in a Fonster update.");
        }

        return Path.Combine(slot, relative);
    }

    public void RestartWith(string candidate)
    {
        var currentState = UpdateLayout.ReadJson<InstallState>(Path.Combine(_root, UpdateLayout.InstallFile));
        if (currentState.Current != _slotId)
            throw new InvalidOperationException("This instance of Fonster is no longer the active version.");
        if (FindPrepared()?.Slot != candidate)
            throw new InvalidOperationException("The prepared update is no longer available.");

        var start = new ProcessStartInfo(Path.Combine(_root, UpdateLayout.LauncherFile))
        {
            WorkingDirectory = _root,
            UseShellExecute = false,
            ArgumentList = { "--apply", candidate, _slotId, Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture) }
        };
        using var launcher = Process.Start(start) ?? throw new InvalidOperationException("Cannot start the updater.");
    }

    public static void ConfirmStartup()
    {
        if (FindInstalled() is not { } installed) return;
        try { File.WriteAllText(Path.Combine(installed._slot, UpdateLayout.ReadyFile), "ready"); }
        catch (Exception error) when (IsUpdateError(error)) { Trace.WriteLine(error); }
    }

    private static bool IsMetadata(string path) =>
        path.Equals(UpdateLayout.VersionFile, StringComparison.OrdinalIgnoreCase) ||
        path.Equals(UpdateLayout.PendingFile, StringComparison.OrdinalIgnoreCase) ||
        path.Equals(UpdateLayout.LockFile, StringComparison.OrdinalIgnoreCase) ||
        path.Equals(UpdateLayout.ReadyFile, StringComparison.OrdinalIgnoreCase);

    private static bool IsEngineFile(string path) => path.StartsWith("Libs/", StringComparison.OrdinalIgnoreCase);

    private static bool HashesMatch(string left, string right) => left.Equals(right, StringComparison.OrdinalIgnoreCase);

    public static bool IsUpdateError(Exception error) =>
        error is IOException or InvalidDataException or UnauthorizedAccessException or HttpRequestException
            or JsonException or InvalidOperationException or OperationCanceledException or Win32Exception;
}
