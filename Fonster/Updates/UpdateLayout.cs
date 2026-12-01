using System;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Fonster.Updates;

internal sealed record InstalledVersion(string Version, string AppHash, string EngineHash);
internal sealed record InstallState(string Current, string? Previous);
internal sealed record ReleaseManifest(string Version, string AppHash, string EngineHash, string FullHash);
internal sealed record PreparedUpdate(string Slot, string Version);

internal static class UpdateLayout
{
    public const string LauncherFile = "Fonster.exe";
    public const string VersionsDirectory = "versions";
    public const string InstallFile = "fonster-install.json";
    public const string VersionFile = "fonster-version.json";
    public const string PendingFile = "fonster-pending.json";
    public const string LockFile = ".fonster-update-lock";
    public const string ReadyFile = ".fonster-ready";
    public const string ConfirmArgument = "--fonster-confirm-update";
    public const string FailedArgument = "--fonster-update-failed";

    public static bool TryParseVersion(string? value, out Version version)
    {
        if (Version.TryParse(value, out var parsed) && parsed.Build >= 0 && parsed.Revision < 0 &&
            parsed.ToString() == value)
        {
            version = parsed;
            return true;
        }

        version = new Version();
        return false;
    }

    public static bool IsHash(string? value) =>
        value is { Length: 64 } && value.All(Uri.IsHexDigit);

    public static string GetSlot(string root, string? id)
    {
        if (!Guid.TryParseExact(id, "N", out _) && !TryParseVersion(id, out _))
            throw new InvalidDataException("Invalid Fonster version directory.");

        return Path.Combine(root, VersionsDirectory, id!);
    }

    public static InstalledVersion ReadVersion(string slot)
    {
        var state = ReadJson<InstalledVersion>(Path.Combine(slot, VersionFile));
        if (!TryParseVersion(state.Version, out _) || !IsHash(state.AppHash) || !IsHash(state.EngineHash))
            throw new InvalidDataException("Invalid Fonster version metadata.");

        return state;
    }

    public static T ReadJson<T>(string path) where T : class =>
        JsonSerializer.Deserialize<T>(File.ReadAllText(path))
        ?? throw new InvalidDataException("Missing Fonster update metadata.");

    public static void WriteJson<T>(string path, T value)
    {
        // The temporary file is on the same volume so the active-version switch is a rename.
        var temporaryPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temporaryPath, FileMode.CreateNew))
            {
                JsonSerializer.Serialize(stream, value);
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporaryPath, path, overwrite: true);
        }
        finally
        {
            TryDeleteFile(temporaryPath);
        }
    }

    public static void TryDeleteFile(string path)
    {
        try { File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    public static void TryDeleteSlot(string root, string? id)
    {
        try
        {
            var slot = GetSlot(root, id);
            if (!Directory.Exists(slot) || File.GetAttributes(slot).HasFlag(FileAttributes.ReparsePoint) ||
                File.GetAttributes(Path.Combine(root, VersionsDirectory)).HasFlag(FileAttributes.ReparsePoint))
                return;

            Directory.Delete(slot, recursive: true);
        }
        catch (InvalidDataException) { }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
