using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace Fonster.Services;

public sealed class MpvPlayer : IDisposable
{
    private const string LibName = "libmpv-2";
    private const int MpvFormatFlag = 3;
    private const int MpvFormatDouble = 5;
    private const string EqualizerLabel = "@fonster-eq";

    private IntPtr _ctx;
    private bool _disposed;
    private bool _hasEqualizerFilter;

    static MpvPlayer()
    {
        NativeLibrary.SetDllImportResolver(typeof(MpvPlayer).Assembly, ResolveMpvLibrary);
    }

    private static IntPtr ResolveMpvLibrary(string libraryName, Assembly assembly, DllImportSearchPath? searchPath)
    {
        if (libraryName != LibName) return IntPtr.Zero;

        string baseDir = AppContext.BaseDirectory;
        string[] candidates =
        [
            Path.Combine(baseDir, "Libs", "libmpv-2.dll"),
            Path.Combine(baseDir, "libmpv-2.dll")
        ];

        foreach (var path in candidates)
        {
            if (File.Exists(path) && NativeLibrary.TryLoad(path, out var handle))
                return handle;
        }

        return IntPtr.Zero;
    }

    public bool IsReady => _ctx != IntPtr.Zero;

    public MpvPlayer() : this(null) { }

    internal MpvPlayer(string? pcmOutputPath)
    {
        try
        {
            SetOption("demuxer-max-bytes", "16777216");
            SetOption("demuxer-max-back-bytes", "4194304");
            _ctx = mpv_create();
            if (_ctx == IntPtr.Zero) return;

            // 纯音频模式：不弹出封面视频窗，播放完保持状态以便准确检测 EOF 自动切歌
            SetOption("vid", "no");
            SetOption("audio-display", "no");
            SetOption("keep-open", pcmOutputPath is null ? "yes" : "no");
            if (pcmOutputPath is not null)
            {
                SetOption("ao", "pcm");
                SetOption("ao-pcm-file", pcmOutputPath);
                SetOption("ao-pcm-waveheader", "no");
                SetOption("audio-format", "s16");
                SetOption("audio-samplerate", ProcessAudioCapture.SampleRate.ToString(CultureInfo.InvariantCulture));
                SetOption("audio-channels", "stereo");
            }

            if (mpv_initialize(_ctx) < 0)
            {
                mpv_terminate_destroy(_ctx);
                _ctx = IntPtr.Zero;
            }
        }
        catch
        {
            _ctx = IntPtr.Zero;
        }
    }

    public void LoadFile(string filePath)
    {
        if (!IsReady) return;
        Command("loadfile", filePath, "replace");
        SetPropertyString("pause", "no");
    }

    internal bool LoadForVisualization(string filePath, double start) =>
        Command("loadfile", filePath, "replace", "0", FormattableString.Invariant($"start={start:0.######}")) >= 0;

    public void SetPause(bool pause)
    {
        if (!IsReady) return;
        SetPropertyString("pause", pause ? "yes" : "no");
    }

    public void Seek(double seconds)
    {
        if (!IsReady) return;
        Command("seek", seconds.ToString("0.###", CultureInfo.InvariantCulture), "absolute");
    }

    public void Stop()
    {
        if (!IsReady) return;
        Command("stop");
    }

    public bool SetEqualizer(IEnumerable<(int Frequency, double Gain)> bands)
    {
        if (!IsReady) return false;

        var filters = bands.Where(band => band.Gain != 0)
            .Select(band => FormattableString.Invariant(
                $"equalizer=f={band.Frequency}:t=q:w=1.4:g={band.Gain}"));
        string graph = string.Join(",", filters);

        if (graph.Length == 0)
        {
            if (_hasEqualizerFilter && Command("af", "remove", EqualizerLabel) < 0)
                return false;

            _hasEqualizerFilter = false;
            return true;
        }

        if (Command("af", "add", $"{EqualizerLabel}:lavfi=[{graph}]") < 0)
            return false;

        _hasEqualizerFilter = true;
        return true;
    }

    public double GetTimePos() => GetPropertyDouble("time-pos");
    public double GetDuration() => GetPropertyDouble("duration");
    public bool IsEofReached() => GetPropertyFlag("eof-reached");

    private void SetOption(string name, string value)
    {
        if (_ctx == IntPtr.Zero) return;
        mpv_set_option_string(_ctx, ToUtf8(name), ToUtf8(value));
    }

    private void SetPropertyString(string name, string value)
    {
        if (_ctx == IntPtr.Zero) return;
        mpv_set_property_string(_ctx, ToUtf8(name), ToUtf8(value));
    }

    private double GetPropertyDouble(string name)
    {
        if (_ctx == IntPtr.Zero) return 0;
        return mpv_get_property_double(_ctx, ToUtf8(name), MpvFormatDouble, out double val) >= 0 ? val : 0;
    }

    private bool GetPropertyFlag(string name)
    {
        if (_ctx == IntPtr.Zero) return false;
        return mpv_get_property_flag(_ctx, ToUtf8(name), MpvFormatFlag, out int val) >= 0 && val != 0;
    }

    private int Command(params string[] args)
    {
        if (_ctx == IntPtr.Zero) return -1;

        var ptrs = new IntPtr[args.Length + 1];
        try
        {
            for (int i = 0; i < args.Length; i++)
            {
                byte[] bytes = ToUtf8(args[i]);
                IntPtr mem = Marshal.AllocHGlobal(bytes.Length);
                Marshal.Copy(bytes, 0, mem, bytes.Length);
                ptrs[i] = mem;
            }

            ptrs[args.Length] = IntPtr.Zero;
            return mpv_command(_ctx, ptrs);
        }
        finally
        {
            for (int i = 0; i < args.Length; i++)
            {
                if (ptrs[i] != IntPtr.Zero)
                    Marshal.FreeHGlobal(ptrs[i]);
            }
        }
    }

    private static byte[] ToUtf8(string s) => Encoding.UTF8.GetBytes(s + "\0");

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        if (_ctx != IntPtr.Zero)
        {
            mpv_terminate_destroy(_ctx);
            _ctx = IntPtr.Zero;
        }
    }

    [DllImport(LibName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr mpv_create();

    [DllImport(LibName, CallingConvention = CallingConvention.Cdecl)]
    private static extern int mpv_initialize(IntPtr ctx);

    [DllImport(LibName, CallingConvention = CallingConvention.Cdecl)]
    private static extern void mpv_terminate_destroy(IntPtr ctx);

    [DllImport(LibName, CallingConvention = CallingConvention.Cdecl)]
    private static extern int mpv_set_option_string(IntPtr ctx, byte[] name, byte[] data);

    [DllImport(LibName, CallingConvention = CallingConvention.Cdecl)]
    private static extern int mpv_set_property_string(IntPtr ctx, byte[] name, byte[] data);

    [DllImport(LibName, CallingConvention = CallingConvention.Cdecl)]
    private static extern int mpv_command(IntPtr ctx, IntPtr[] args);

    [DllImport(LibName, CallingConvention = CallingConvention.Cdecl, EntryPoint = "mpv_get_property")]
    private static extern int mpv_get_property_double(IntPtr ctx, byte[] name, int format, out double data);

    [DllImport(LibName, CallingConvention = CallingConvention.Cdecl, EntryPoint = "mpv_get_property")]
    private static extern int mpv_get_property_flag(IntPtr ctx, byte[] name, int format, out int data);

}
