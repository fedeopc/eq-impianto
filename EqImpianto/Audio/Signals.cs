using NAudio.Wave;

namespace EqImpianto.Audio;

/// <summary>
/// Uno o più sweep in sequenza, ciascuno sui canali indicati, seguiti da una coda di silenzio.
/// </summary>
public sealed class SweepSequenceProvider : ISampleProvider
{
    private readonly float[] _sweep;
    private readonly (int Start, int[] Channels)[] _segments;
    private readonly long _total;
    private long _pos;

    public SweepSequenceProvider(int fs, int channels, float[] sweep, IReadOnlyList<(double StartSec, int[] Channels)> segments, double tailSeconds)
    {
        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(fs, channels);
        _sweep = sweep;
        _segments = segments.Select(s => ((int)Math.Round(s.StartSec * fs), s.Channels)).ToArray();
        var last = _segments.Length == 0 ? 0 : _segments.Max(s => s.Start);
        _total = last + sweep.Length + (long)(tailSeconds * fs);
    }

    public WaveFormat WaveFormat { get; }

    public int Read(float[] buffer, int offset, int count)
    {
        var ch = WaveFormat.Channels;
        var frames = (int)Math.Min(count / ch, _total - _pos);
        if (frames <= 0) return 0;
        Array.Clear(buffer, offset, frames * ch);
        for (var i = 0; i < frames; i++)
        {
            var t = _pos + i;
            foreach (var (start, chans) in _segments)
            {
                var k = t - start;
                if (k < 0 || k >= _sweep.Length) continue;
                foreach (var c in chans)
                    if (c >= 0 && c < ch) buffer[offset + i * ch + c] += _sweep[k];
            }
        }
        _pos += frames;
        return frames * ch;
    }
}

/// <summary>Rumore rosa (filtro di Paul Kellet) sui canali indicati, per regolare il volume.</summary>
public sealed class PinkNoiseProvider : ISampleProvider
{
    private readonly int[] _channels;
    private readonly float _amp;
    private readonly long _total;
    private readonly Random _rnd = new();
    private long _pos;
    private double _b0, _b1, _b2, _b3, _b4, _b5, _b6;

    public PinkNoiseProvider(int fs, int channels, int[] outChannels, double levelDb, double seconds)
    {
        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(fs, channels);
        _channels = outChannels;
        _amp = (float)(Math.Pow(10, levelDb / 20) * 0.11);
        _total = (long)(seconds * fs);
    }

    public WaveFormat WaveFormat { get; }

    public int Read(float[] buffer, int offset, int count)
    {
        var ch = WaveFormat.Channels;
        var frames = (int)Math.Min(count / ch, _total - _pos);
        if (frames <= 0) return 0;
        Array.Clear(buffer, offset, frames * ch);
        for (var i = 0; i < frames; i++)
        {
            var white = _rnd.NextDouble() * 2 - 1;
            _b0 = 0.99886 * _b0 + white * 0.0555179;
            _b1 = 0.99332 * _b1 + white * 0.0750759;
            _b2 = 0.96900 * _b2 + white * 0.1538520;
            _b3 = 0.86650 * _b3 + white * 0.3104856;
            _b4 = 0.55000 * _b4 + white * 0.5329522;
            _b5 = -0.7616 * _b5 - white * 0.0168980;
            var pink = _b0 + _b1 + _b2 + _b3 + _b4 + _b5 + _b6 + white * 0.5362;
            _b6 = white * 0.115926;
            var v = (float)(pink * _amp);
            foreach (var c in _channels)
                if (c >= 0 && c < ch) buffer[offset + i * ch + c] = v;
        }
        _pos += frames;
        return frames * ch;
    }
}
