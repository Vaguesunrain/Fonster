using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;

namespace Fonster.Services;

internal sealed class ProcessAudioCapture : IDisposable
{
    internal const int SampleRate = 44100;
    internal const int BufferSize = 2048;
    private const short Channels = 2;
    private const short BlockAlign = Channels * sizeof(short);
    private const uint Loopback = 0x00020000;
    private const uint EventCallback = 0x00040000;
    private const uint AutoConvertPcm = 0x80000000;
    private const uint Silent = 0x02;

    private readonly short[] _samples = new short[BufferSize];
    private int _writeIndex;
    private long _lastPacketTime = -1000;
    private volatile bool _disposed;

    [SupportedOSPlatform("windows10.0.20348")]
    internal ProcessAudioCapture() => _ = Task.Run(CaptureAsync);

    internal void ReadLatest(Span<short> destination)
    {
        lock (_samples)
        {
            if (Environment.TickCount64 - _lastPacketTime > 150)
            {
                destination.Clear();
                return;
            }

            int start = (_writeIndex + _samples.Length - destination.Length) % _samples.Length;
            int first = Math.Min(destination.Length, _samples.Length - start);
            _samples.AsSpan(start, first).CopyTo(destination);
            _samples.AsSpan(0, destination.Length - first).CopyTo(destination[first..]);
        }
    }

    public void Dispose() => _disposed = true;

    [SupportedOSPlatform("windows10.0.20348")]
    private async Task CaptureAsync()
    {
        try
        {
            if (_disposed) return;
            IAudioClient client = await ActivateAsync().ConfigureAwait(false);
            try
            {
                if (!_disposed) Capture(client);
            }
            finally
            {
                Marshal.ReleaseComObject(client);
            }
        }
        catch (Exception e) when (e is COMException or InvalidCastException)
        {
            Debug.WriteLine($"Oscilloscope audio capture: {e.Message}");
        }
    }

    [SupportedOSPlatform("windows10.0.20348")]
    private static async Task<IAudioClient> ActivateAsync()
    {
        var completion = new ActivationCompletion();
        var parameters = new ActivationParameters(1, Environment.ProcessId, 0);
        IntPtr data = Marshal.AllocCoTaskMem(Marshal.SizeOf<ActivationParameters>());
        IntPtr operation = IntPtr.Zero;
        try
        {
            Marshal.StructureToPtr(parameters, data, false);
            var variant = new ActivationVariant
            {
                Type = 65, // VT_BLOB
                Size = Marshal.SizeOf<ActivationParameters>(),
                Data = data
            };
            Guid iid = typeof(IAudioClient).GUID;
            Marshal.ThrowExceptionForHR(ActivateAudioInterfaceAsync(
                @"VAD\Process_Loopback", in iid, in variant, completion, out operation));
            return await completion.Result.Task.ConfigureAwait(false);
        }
        finally
        {
            if (operation != IntPtr.Zero) Marshal.Release(operation);
            Marshal.FreeCoTaskMem(data);
        }
    }

    [SupportedOSPlatform("windows10.0.20348")]
    private void Capture(IAudioClient client)
    {
        using var ready = new AutoResetEvent(false);
        var format = new WaveFormat
        {
            Tag = 1, // WAVE_FORMAT_PCM
            ChannelCount = Channels,
            SamplesPerSecond = SampleRate,
            BytesPerSecond = SampleRate * BlockAlign,
            BlockAlignment = BlockAlign,
            BitsPerSample = 16
        };

        client.Initialize(0, Loopback | EventCallback | AutoConvertPcm, 0, 0, in format, IntPtr.Zero);
        client.SetEventHandle(ready.SafeWaitHandle.DangerousGetHandle());
        Guid iid = typeof(IAudioCaptureClient).GUID;
        client.GetService(in iid, out object service);
        try
        {
            var capture = (IAudioCaptureClient)service;
            client.Start();
            try
            {
                while (!_disposed)
                {
                    if (ready.WaitOne(30)) ReadPackets(capture);
                }
            }
            finally
            {
                client.Stop();
            }
        }
        finally
        {
            Marshal.ReleaseComObject(service);
        }
    }

    private void ReadPackets(IAudioCaptureClient capture)
    {
        while (!_disposed)
        {
            capture.GetNextPacketSize(out int available);
            if (available == 0) break;
            capture.GetBuffer(out IntPtr data, out int frames, out uint flags, out _, out _);
            try
            {
                lock (_samples)
                {
                    // Display one channel so out-of-phase stereo material cannot cancel the trace.
                    bool silent = (flags & Silent) != 0;
                    for (int i = Math.Max(0, frames - _samples.Length); i < frames; i++)
                    {
                        _samples[_writeIndex] = silent ? (short)0 : Marshal.ReadInt16(data, i * BlockAlign);
                        _writeIndex = (_writeIndex + 1) % _samples.Length;
                    }
                    _lastPacketTime = Environment.TickCount64;
                }
            }
            finally
            {
                capture.ReleaseBuffer(frames);
            }
        }
    }

    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    private sealed class ActivationCompletion : IActivationCompletion
    {
        internal TaskCompletionSource<IAudioClient> Result { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void ActivateCompleted(IActivationOperation operation)
        {
            try
            {
                operation.GetActivateResult(out int result, out object? client);
                Marshal.ThrowExceptionForHR(result);
                Result.TrySetResult((IAudioClient)(client ?? throw new COMException()));
            }
            catch (Exception e)
            {
                Result.TrySetException(e);
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct ActivationParameters(int type, int processId, int loopbackMode)
    {
        internal readonly int Type = type;
        internal readonly int ProcessId = processId;
        internal readonly int LoopbackMode = loopbackMode;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ActivationVariant
    {
        internal ushort Type;
        private ushort _reserved1, _reserved2, _reserved3;
        internal int Size;
        internal IntPtr Data;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    private struct WaveFormat
    {
        internal short Tag, ChannelCount;
        internal int SamplesPerSecond, BytesPerSecond;
        internal short BlockAlignment, BitsPerSample, ExtraSize;
    }

    [DllImport("Mmdevapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int ActivateAudioInterfaceAsync(string device, in Guid iid,
        in ActivationVariant parameters, IActivationCompletion completion, out IntPtr operation);

    [ComImport, Guid("41D949AB-9862-444A-80F6-C261334DA5EB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IActivationCompletion
    {
        void ActivateCompleted(IActivationOperation operation);
    }

    [ComImport, Guid("72A22D78-CDE4-431D-B8CC-843A71199B6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IActivationOperation
    {
        void GetActivateResult(out int result, [MarshalAs(UnmanagedType.IUnknown)] out object? client);
    }

    [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioClient
    {
        void Initialize(int shareMode, uint flags, long duration, long periodicity,
            in WaveFormat format, IntPtr session);
        void GetBufferSize(out uint frames);
        void GetStreamLatency(out long latency);
        void GetCurrentPadding(out uint frames);
        void IsFormatSupported(int shareMode, in WaveFormat format, out IntPtr closest);
        void GetMixFormat(out IntPtr format);
        void GetDevicePeriod(out long normal, out long minimum);
        void Start();
        void Stop();
        void Reset();
        void SetEventHandle(IntPtr handle);
        void GetService(in Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object service);
    }

    [ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioCaptureClient
    {
        void GetBuffer(out IntPtr data, out int frames, out uint flags, out ulong position, out ulong timestamp);
        void ReleaseBuffer(int frames);
        void GetNextPacketSize(out int frames);
    }
}
