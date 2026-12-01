using System.ComponentModel;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Fonster.Updates;

var root = AppContext.BaseDirectory;
var statePath = Path.Combine(root, UpdateLayout.InstallFile);
var mutexKey = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
    Path.TrimEndingDirectorySeparator(root).ToUpperInvariant())));
using var mutex = new Mutex(false, "Local\\FonsterLauncher-" + mutexKey);

try
{
    try
    {
        if (!mutex.WaitOne(TimeSpan.FromSeconds(75))) return;
    }
    catch (AbandonedMutexException) { }

    try
    {
        var state = UpdateLayout.ReadJson<InstallState>(statePath);
        if (args is ["--apply", var candidate, var previous, var parentPid])
        {
            if (!int.TryParse(parentPid, out int pid) || state.Current != previous ||
                !Guid.TryParseExact(candidate, "N", out _)) return;

            var pendingPath = Path.Combine(UpdateLayout.GetSlot(root, state.Current), UpdateLayout.PendingFile);
            try
            {
                var pending = UpdateLayout.ReadJson<PreparedUpdate>(pendingPath);
                if (pending.Slot != candidate)
                    throw new InvalidDataException("The prepared Fonster update changed.");

                ApplyUpdate(state, candidate, pid);
                UpdateLayout.TryDeleteFile(pendingPath);
            }
            catch (TimeoutException error)
            {
                LogFailure(error);
            }
            catch (Exception error) when (IsLaunchError(error))
            {
                LogFailure(error);
                UpdateLayout.TryDeleteFile(pendingPath);
                UpdateLayout.TryDeleteSlot(root, candidate);
                using var fallback = StartApp(state.Current, [UpdateLayout.FailedArgument]);
            }
        }
        else
        {
            try
            {
                using var app = StartApp(state.Current, args);
            }
            catch (Exception error) when (state.Previous is not null && IsLaunchError(error))
            {
                LogFailure(error);
                UpdateLayout.WriteJson(statePath, new InstallState(state.Previous, null));
                using var fallback = StartApp(state.Previous, [UpdateLayout.FailedArgument]);
            }
        }
    }
    finally
    {
        mutex.ReleaseMutex();
    }
}
catch (Exception error) when (IsLaunchError(error))
{
    LogFailure(error);
}

void ApplyUpdate(InstallState state, string candidate, int parentPid)
{
    var candidateSlot = UpdateLayout.GetSlot(root, candidate);
    var next = UpdateLayout.ReadVersion(candidateSlot);
    var current = UpdateLayout.ReadVersion(UpdateLayout.GetSlot(root, state.Current));
    if (Version.Parse(next.Version) <= Version.Parse(current.Version))
        throw new InvalidDataException("The staged Fonster release is not newer.");

    try
    {
        using var parent = Process.GetProcessById(parentPid);
        if (!parent.WaitForExit(30000))
            throw new TimeoutException("Fonster did not close for the update.");
    }
    catch (ArgumentException)
    {
        // The previous process already exited.
    }

    var readyPath = Path.Combine(candidateSlot, UpdateLayout.ReadyFile);
    File.Delete(readyPath);
    using var trial = StartApp(candidate, [UpdateLayout.ConfirmArgument]);
    try
    {
        var timer = Stopwatch.StartNew();
        while (!File.Exists(readyPath))
        {
            if (trial.WaitForExit(100) || timer.Elapsed >= TimeSpan.FromSeconds(30))
                throw new InvalidOperationException("The updated Fonster did not open its main window.");
        }

        UpdateLayout.WriteJson(statePath, new InstallState(candidate, state.Current));
    }
    catch
    {
        if (!trial.HasExited)
        {
            trial.Kill();
            trial.WaitForExit(3000);
        }
        throw;
    }
    finally
    {
        UpdateLayout.TryDeleteFile(readyPath);
    }

    if (state.Previous is not null && state.Previous != state.Current && state.Previous != candidate)
        UpdateLayout.TryDeleteSlot(root, state.Previous);
}

Process StartApp(string? slotId, string[] arguments)
{
    var slot = UpdateLayout.GetSlot(root, slotId);
    var start = new ProcessStartInfo(Path.Combine(slot, UpdateLayout.LauncherFile))
    {
        WorkingDirectory = slot,
        UseShellExecute = false
    };
    foreach (var argument in arguments) start.ArgumentList.Add(argument);
    return Process.Start(start) ?? throw new InvalidOperationException("Fonster did not start.");
}

void LogFailure(Exception error)
{
    try { File.WriteAllText(Path.Combine(root, "fonster-update.log"), error.ToString()); }
    catch (IOException) { }
    catch (UnauthorizedAccessException) { }
}

static bool IsLaunchError(Exception error) =>
    error is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or InvalidOperationException
        or Win32Exception or TimeoutException;
