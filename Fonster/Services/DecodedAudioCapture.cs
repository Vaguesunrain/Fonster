using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Fonster.Services;

internal sealed class DecodedAudioCapture : IDisposable
{
    private const int SampleRate = ProcessAudioCapture.SampleRate;
    private const int BytesPerFrame = 2 * sizeof(short);
    private const int ReadAheadFrames = SampleRate / 5;

    private readonly short[] _frames = new short[SampleRate * 2];
    private readonly SemaphoreSlim _requested = new(0, 1);
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _worker;
    private readonly string _path;
    private readonly double _startTime;
    private long _writtenFrames;
    private long _requestedFrame;
    private bool _disposed;

    internal DecodedAudioCapture(string path, double position)
    {
        _path = path;
        _startTime = Math.Max(0, position - 0.1);
        _requestedFrame = FrameAt(position);
        _worker = Task.Run(() => DecodeAsync(_stop.Token));
    }

    internal bool CanFollow(string path, double position)
    {
        if (path != _path || position < _startTime) return false;

        long frame = FrameAt(position);
        lock (_frames)
        {
            long oldest = Math.Max(0, _writtenFrames - _frames.Length);
            return Math.Max(0, frame - AudioSpectrum.SampleCount) >= oldest &&
                   frame <= _requestedFrame + SampleRate;
        }
    }

    internal void ReadLatest(double position, Span<short> destination)
    {
        long end = FrameAt(position);
        destination.Clear();
        lock (_frames)
        {
            _requestedFrame = end;
            int length = (int)Math.Min(end, destination.Length);
            if (end <= _writtenFrames && end - length >= _writtenFrames - _frames.Length)
            {
                int start = (int)((end - length) % _frames.Length);
                int first = Math.Min(length, _frames.Length - start);
                var output = destination[^length..];
                _frames.AsSpan(start, first).CopyTo(output);
                _frames.AsSpan(0, length - first).CopyTo(output[first..]);
            }
        }
        if (_requested.CurrentCount == 0) _requested.Release();
    }

    private long FrameAt(double time) => Math.Max(0L, (long)Math.Round((time - _startTime) * SampleRate));

    private async Task DecodeAsync(CancellationToken token)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            string pipeName = $"Fonster-visualizer-{Guid.NewGuid():N}";
            using var decoder = new MpvPlayer($@"\\.\pipe\{pipeName}");
            // The pipe must close before the decoder, which may be blocked writing PCM.
            using var pipe = new NamedPipeServerStream(pipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly, 8192, 0);
            using (var connectTimeout = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                connectTimeout.CancelAfter(TimeSpan.FromSeconds(5));
                var connected = pipe.WaitForConnectionAsync(connectTimeout.Token);
                if (!decoder.LoadForVisualization(_path, _startTime))
                    connectTimeout.Cancel();
                await connected.ConfigureAwait(false);
            }

            var bytes = new byte[AudioSpectrum.SampleCount * BytesPerFrame];
            while (!token.IsCancellationRequested)
            {
                int count;
                lock (_frames)
                {
                    long remaining = _requestedFrame + ReadAheadFrames - _writtenFrames;
                    count = (int)Math.Clamp(remaining, 0, bytes.Length / BytesPerFrame);
                }
                if (count == 0)
                {
                    await _requested.WaitAsync(token).ConfigureAwait(false);
                    continue;
                }

                int length = count * BytesPerFrame;
                int read = await pipe.ReadAtLeastAsync(bytes.AsMemory(0, length), length, false, token)
                    .ConfigureAwait(false);
                AppendFrames(bytes.AsSpan(0, read - read % BytesPerFrame));
                if (read < length) break;
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine($"Visualizer audio decoding: {e.Message}");
        }
    }

    private void AppendFrames(ReadOnlySpan<byte> bytes)
    {
        var stereo = MemoryMarshal.Cast<byte, short>(bytes);
        lock (_frames)
        {
            for (int i = 0; i < stereo.Length; i += 2)
                _frames[_writtenFrames++ % _frames.Length] = stereo[i];
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _stop.Cancel();
        _ = _worker.ContinueWith(_ =>
        {
            _requested.Dispose();
            _stop.Dispose();
        }, TaskScheduler.Default);
    }
}
