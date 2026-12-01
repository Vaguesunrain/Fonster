using System;
using System.Numerics;

namespace Fonster.Services;

internal sealed class AudioSpectrum
{
    internal const int SampleCount = ProcessAudioCapture.BufferSize;
    internal const int BandCount = 48;

    private static readonly double[] Window = new double[SampleCount];
    private static readonly Complex[] Twiddles = new Complex[SampleCount / 2];
    private static readonly (int Start, int End)[] Bands = new (int, int)[BandCount];

    private readonly Complex[] _bins = new Complex[SampleCount];
    private readonly double[] _levels = new double[BandCount];

    static AudioSpectrum()
    {
        for (int i = 0; i < SampleCount; i++)
            Window[i] = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (SampleCount - 1));
        for (int i = 0; i < Twiddles.Length; i++)
            Twiddles[i] = Complex.FromPolarCoordinates(1, -2 * Math.PI * i / SampleCount);
        for (int i = 0; i < BandCount; i++)
        {
            int start = Math.Max(1, (int)Math.Floor(BandEdge(i)));
            int end = Math.Max(start + 1, (int)Math.Floor(BandEdge(i + 1)));
            Bands[i] = (start, end);
        }

        // Give the lower octaves comparable horizontal space to the upper octaves.
        static double BandEdge(int index) =>
            30 * Math.Pow(20000.0 / 30, (double)index / BandCount) * SampleCount / ProcessAudioCapture.SampleRate;
    }

    internal ReadOnlySpan<double> Levels => _levels;

    internal void Clear() => Array.Clear(_levels);

    internal void Update(ReadOnlySpan<short> samples, bool smooth)
    {
        // Bit-reversed input order for an in-place radix-2 transform.
        for (int i = 0, reversed = 0; i < SampleCount; i++)
        {
            _bins[reversed] = samples[i] * Window[i] / 32768;
            int bit = SampleCount / 2;
            while ((reversed & bit) != 0)
            {
                reversed ^= bit;
                bit >>= 1;
            }
            reversed ^= bit;
        }

        for (int length = 2; length <= SampleCount; length *= 2)
        {
            int half = length / 2;
            int twiddleStep = SampleCount / length;
            for (int start = 0; start < SampleCount; start += length)
            {
                for (int i = 0; i < half; i++)
                {
                    Complex even = _bins[start + i];
                    Complex odd = _bins[start + i + half] * Twiddles[i * twiddleStep];
                    _bins[start + i] = even + odd;
                    _bins[start + i + half] = even - odd;
                }
            }
        }

        Span<double> bands = stackalloc double[BandCount];
        for (int i = 0; i < bands.Length; i++)
        {
            double peakPower = 0;
            for (int bin = Bands[i].Start; bin < Bands[i].End; bin++)
            {
                Complex value = _bins[bin];
                peakPower = Math.Max(peakPower, value.Real * value.Real + value.Imaginary * value.Imaginary);
            }
            // Compensate for the Hann window and the negative-frequency half of the spectrum.
            double amplitude = Math.Sqrt(peakPower) * 4 / SampleCount;
            bands[i] = Math.Clamp((20 * Math.Log10(Math.Max(amplitude, 1e-6)) + 68) / 68, 0, 1);
        }

        for (int i = 0; i < bands.Length; i++)
        {
            double left = bands[Math.Max(0, i - 1)];
            double right = bands[Math.Min(bands.Length - 1, i + 1)];
            double target = (left + 4 * bands[i] + right) / 6;
            double weight = target > _levels[i] ? 0.32 : 0.16;
            _levels[i] = smooth ? _levels[i] + (target - _levels[i]) * weight : target;
        }
    }
}
