using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Avalonia;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Fonster.Updates;

namespace Fonster.ViewModels.Components;

public partial class SettingViewModel
{
    private readonly UpdateService? _updates = UpdateService.FindInstalled();
    private ReleaseManifest? _offeredUpdate;
    private PreparedUpdate? _preparedUpdate;
    private string? _updateStatusKey;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanCheckForUpdates))]
    [NotifyPropertyChangedFor(nameof(CanDownloadUpdate))]
    private bool _isUpdateBusy;

    public string RepositoryUrl => UpdateService.RepositoryUrl;
    public string? InstalledUpdateVersion => _updates is null ? null : $"v{_updates.Current.Version}";
    public string AboutDescription => string.Format(LocalizedText("Setting.AboutDesc"), _updates?.Current.Version ?? "0.1");
    public bool CanCheckForUpdates => _updates is not null && !IsUpdateBusy && !IsUpdateReady;
    public bool HasUpdateToDownload => _offeredUpdate is not null && !IsUpdateReady;
    public bool CanDownloadUpdate => HasUpdateToDownload && !IsUpdateBusy;
    public bool IsUpdateReady => _preparedUpdate is not null;

    public string UpdateStatusText
    {
        get
        {
            var key = _updateStatusKey ?? (_updates is null
                ? "Updater.PortableRequired"
                : IsUpdateReady
                    ? "Updater.Ready"
                    : Array.IndexOf(Environment.GetCommandLineArgs(), UpdateLayout.FailedArgument) >= 0
                    ? "Updater.StartFailed"
                    : "Updater.Idle");

            var text = LocalizedText(key);
            var version = _preparedUpdate?.Version ?? _offeredUpdate?.Version;
            return version is null ? text : string.Format(text, version);
        }
    }

    [RelayCommand]
    private async Task CheckForUpdates()
    {
        if (_updates is null || !CanCheckForUpdates) return;

        IsUpdateBusy = true;
        _offeredUpdate = null;
        SetUpdateStatus("Updater.Checking");
        try
        {
            _offeredUpdate = await _updates.GetLatestAsync();
            SetUpdateStatus(_offeredUpdate is null ? "Updater.UpToDate" : "Updater.Available");
        }
        catch (FileNotFoundException)
        {
            SetUpdateStatus("Updater.NoRelease");
        }
        catch (Exception error) when (UpdateService.IsUpdateError(error))
        {
            Trace.WriteLine(error);
            SetUpdateStatus("Updater.CheckFailed");
        }
        finally
        {
            IsUpdateBusy = false;
        }
    }

    [RelayCommand]
    private async Task DownloadUpdate()
    {
        if (_updates is null || _offeredUpdate is not { } release || !CanDownloadUpdate) return;

        IsUpdateBusy = true;
        SetUpdateStatus("Updater.Downloading");
        try
        {
            _preparedUpdate = await Task.Run(() => _updates.PrepareAsync(release));
            SetUpdateStatus("Updater.Ready");
        }
        catch (Exception error) when (UpdateService.IsUpdateError(error))
        {
            Trace.WriteLine(error);
            SetUpdateStatus("Updater.DownloadFailed");
        }
        finally
        {
            IsUpdateBusy = false;
        }
    }

    internal bool TryRestartForUpdate()
    {
        if (_updates is null || _preparedUpdate is not { } pending) return false;

        try
        {
            _updates.RestartWith(pending.Slot);
            return true;
        }
        catch (Exception error) when (UpdateService.IsUpdateError(error))
        {
            Trace.WriteLine(error);
            SetUpdateStatus("Updater.RestartFailed");
            return false;
        }
    }

    private void SetUpdateStatus(string key)
    {
        _updateStatusKey = key;
        OnPropertyChanged(nameof(UpdateStatusText));
        OnPropertyChanged(nameof(HasUpdateToDownload));
        OnPropertyChanged(nameof(CanDownloadUpdate));
        OnPropertyChanged(nameof(IsUpdateReady));
        OnPropertyChanged(nameof(CanCheckForUpdates));
    }

    private static string LocalizedText(string key) =>
        Application.Current is { } app &&
        app.TryGetResource(key, app.ActualThemeVariant, out var resource) &&
        resource is string text ? text : "";
}
