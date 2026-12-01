using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Fonster.Models;
using Fonster.Services;

namespace Fonster.Views.Components;

public sealed class PlaybackOscilloscope : Control
{
    public static readonly StyledProperty<bool> IsPlayingProperty =
        AvaloniaProperty.Register<PlaybackOscilloscope, bool>(nameof(IsPlaying));

    public static readonly StyledProperty<bool> CaptureEnabledProperty =
        AvaloniaProperty.Register<PlaybackOscilloscope, bool>(nameof(CaptureEnabled));

    public static readonly StyledProperty<IBrush?> StrokeProperty =
        AvaloniaProperty.Register<PlaybackOscilloscope, IBrush?>(nameof(Stroke));

    public static readonly StyledProperty<AudioVisualizationMode> ModeProperty =
        AvaloniaProperty.Register<PlaybackOscilloscope, AudioVisualizationMode>(nameof(Mode));

    private const int SweepSamples = ProcessAudioCapture.SampleRate / 50;
    private const int TriggerSamples = SweepSamples / 4;

    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly short[] _samples = new short[AudioSpectrum.SampleCount];
    private AudioSpectrum? _spectrum;
    private ProcessAudioCapture? _capture;
    private DecodedAudioCapture? _decodedCapture;
    private bool _attached;

    static PlaybackOscilloscope() => AffectsRender<PlaybackOscilloscope>(StrokeProperty, ModeProperty);

    public PlaybackOscilloscope() => _timer.Tick += (_, _) => ReadFrame();

    public bool IsPlaying
    {
        get => GetValue(IsPlayingProperty);
        set => SetValue(IsPlayingProperty, value);
    }

    public bool CaptureEnabled
    {
        get => GetValue(CaptureEnabledProperty);
        set => SetValue(CaptureEnabledProperty, value);
    }

    public IBrush? Stroke
    {
        get => GetValue(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    public AudioVisualizationMode Mode
    {
        get => GetValue(ModeProperty);
        set => SetValue(ModeProperty, value);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _attached = true;
        UpdateCapture();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _attached = false;
        UpdateCapture();
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsPlayingProperty || change.Property == CaptureEnabledProperty)
            UpdateCapture();
        else if (change.Property == ModeProperty && Mode == AudioVisualizationMode.Spectrum)
            UpdateSpectrum(smooth: false);
    }

    private void UpdateCapture()
    {
        if (!_attached || !CaptureEnabled)
        {
            _timer.Stop();
            _capture?.Dispose();
            _capture = null;
            Clear();
            return;
        }

        if (!IsPlaying)
        {
            _timer.Stop();
            return;
        }

        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 20348))
            _capture ??= new ProcessAudioCapture();
        _timer.Start();
    }

    private void ReadFrame()
    {
        if (_capture is not null)
            _capture.ReadLatest(_samples);
        else if (OperatingSystem.IsWindows())
        {
            var player = PlaybackService.Instance;
            if (!player.IsUserSeeking && player.CurrentSong is { FilePath.Length: > 0 } song)
                ReadDecodedFrame(song.FilePath, player.CurrentPosition);
        }

        if (Mode == AudioVisualizationMode.Spectrum)
            UpdateSpectrum(smooth: true);
        InvalidateVisual();
    }

    private void ReadDecodedFrame(string path, double position)
    {
        if (_decodedCapture is null || !_decodedCapture.CanFollow(path, position))
        {
            Clear();
            _decodedCapture = new DecodedAudioCapture(path, position);
        }
        _decodedCapture.ReadLatest(position, _samples);
    }

    private void UpdateSpectrum(bool smooth) => (_spectrum ??= new AudioSpectrum()).Update(_samples, smooth);

    internal void Clear()
    {
        _decodedCapture?.Dispose();
        _decodedCapture = null;
        Array.Clear(_samples);
        _spectrum?.Clear();
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        double width = Bounds.Width;
        double height = Bounds.Height;
        if (Stroke is not { } stroke || width < 2 || height < 6) return;

        Span<Point> points = stackalloc Point[SweepSamples];
        int count = Mode == AudioVisualizationMode.Spectrum
            ? BuildSpectrumPoints(points, width, height)
            : BuildWaveformPoints(points, width, height);
        if (count < 2) return;

        var trace = new StreamGeometry();
        using (var path = trace.Open())
        {
            path.BeginFigure(points[0], isFilled: false);
            for (int i = 1; i < count - 1; i++)
            {
                Point previous = points[i];
                Point next = points[i + 1];
                path.QuadraticBezierTo(previous, new Point((previous.X + next.X) / 2, (previous.Y + next.Y) / 2));
            }
            path.QuadraticBezierTo(points[count - 2], points[count - 1]);
            path.EndFigure(isClosed: false);
        }
        context.DrawGeometry(null, new Pen(stroke, 1.35,
            lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), trace);
    }

    private int BuildWaveformPoints(Span<Point> points, double width, double height)
    {
        double center = height / 2;
        double scale = (center - 3) / 32768;
        int offset = _samples.Length - SweepSamples - TriggerSamples;
        int trigger = FindRisingTrigger(offset);
        int stride = Math.Max(1, SweepSamples / (int)width);
        int count = 0;
        for (int i = 0; i < SweepSamples - 1; i += stride)
            points[count++] = new Point(1 + (width - 2) * i / (SweepSamples - 1), center - _samples[trigger + i] * scale);
        points[count++] = new Point(width - 1, center - _samples[trigger + SweepSamples - 1] * scale);
        return count;
    }

    private int BuildSpectrumPoints(Span<Point> points, double width, double height)
    {
        if (_spectrum is null) return 0;

        var levels = _spectrum.Levels;
        for (int i = 0; i < levels.Length; i++)
            points[i] = new Point(1 + (width - 2) * i / (levels.Length - 1), height - 2 - levels[i] * (height - 4));
        return levels.Length;
    }

    private int FindRisingTrigger(int offset)
    {
        int trigger = offset;
        int steepestRise = 0;
        for (int i = offset + 1; i <= offset + TriggerSamples; i++)
        {
            int rise = _samples[i] - _samples[i - 1];
            if (_samples[i - 1] <= 0 && _samples[i] > 0 && rise > steepestRise)
            {
                steepestRise = rise;
                trigger = i;
            }
        }
        return trigger;
    }
}
