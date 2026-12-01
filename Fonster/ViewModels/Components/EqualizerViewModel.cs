using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Fonster.Services;

namespace Fonster.ViewModels.Components;

public partial class EqualizerBand : ObservableObject
{
    public int Frequency { get; }
    public string Label => Frequency < 1000 ? $"{Frequency} Hz" : $"{Frequency / 1000} kHz";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(GainLabel))]
    private double _gain;

    public string GainLabel => $"{Gain:+0;-0;0} dB";

    public EqualizerBand(int frequency) => Frequency = frequency;
}

public partial class EqualizerViewModel : ViewModelBase
{
    private static readonly string SettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Fonster", "equalizer.json");

    private readonly Action _close;
    private readonly DispatcherTimer _applyTimer = new() { Interval = TimeSpan.FromMilliseconds(120) };

    public IReadOnlyList<EqualizerBand> Bands { get; } =
        new[] { 31, 63, 125, 250, 500, 1000, 2000, 4000, 8000, 16000 }
            .Select(frequency => new EqualizerBand(frequency)).ToArray();

    [ObservableProperty]
    private bool _isEnabled;

    [ObservableProperty]
    private bool _hasApplyError;

    public EqualizerViewModel(Action close)
    {
        _close = close;
        LoadSettings();
        if (IsEnabled) Apply();

        _applyTimer.Tick += (_, _) => ApplyAndSave();
        foreach (var band in Bands)
            band.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName != nameof(EqualizerBand.Gain)) return;
                _applyTimer.Stop();
                _applyTimer.Start();
            };
    }

    partial void OnIsEnabledChanged(bool value) => ApplyAndSave();

    private void Apply()
    {
        HasApplyError = !PlaybackService.Instance.SetEqualizer(
            IsEnabled ? Bands.Select(band => (band.Frequency, band.Gain)) : []);
    }

    private void ApplyAndSave()
    {
        _applyTimer.Stop();
        Apply();
        SaveSettings();
    }

    public void FlushPendingChanges()
    {
        if (_applyTimer.IsEnabled) ApplyAndSave();
    }

    private void LoadSettings()
    {
        try
        {
            if (!File.Exists(SettingsPath)) return;
            var settings = JsonSerializer.Deserialize<EqualizerSettings>(File.ReadAllText(SettingsPath));
            if (settings is null) return;

            _isEnabled = settings.IsEnabled;
            if (settings.Gains is null) return;

            foreach (var band in Bands)
                if (settings.Gains.TryGetValue(band.Frequency, out var gain) && double.IsFinite(gain))
                    band.Gain = Math.Clamp(gain, -12, 12);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Trace.TraceWarning("Could not load equalizer settings: {0}", ex.Message);
        }
    }

    private void SaveSettings()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            var settings = new EqualizerSettings(IsEnabled,
                Bands.ToDictionary(band => band.Frequency, band => band.Gain));
            string temporaryPath = $"{SettingsPath}.{Guid.NewGuid():N}.tmp";
            try
            {
                File.WriteAllText(temporaryPath, JsonSerializer.Serialize(settings));
                File.Move(temporaryPath, SettingsPath, overwrite: true);
            }
            finally
            {
                File.Delete(temporaryPath);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning("Could not save equalizer settings: {0}", ex.Message);
        }
    }

    private sealed record EqualizerSettings(bool IsEnabled, Dictionary<int, double>? Gains);

    [RelayCommand]
    private void Reset()
    {
        foreach (var band in Bands)
            band.Gain = 0;

        ApplyAndSave();
    }

    [RelayCommand]
    private void Close()
    {
        FlushPendingChanges();
        _close();
    }
}
