using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace EqImpianto.Audio;

public sealed record DeviceInfo(string Id, string Name, int Channels, int SampleRate)
{
    public override string ToString() => Name;
}

/// <summary>
/// Ingresso e uscita audio tramite WASAPI (modalità condivisa).
/// L'ingresso resta sempre aperto per il misuratore di livello; durante una misura
/// lo stesso flusso viene registrato mentre parte lo sweep in uscita.
/// </summary>
public sealed class AudioEngine : IDisposable
{
    private static readonly Guid FloatSubType = new("00000003-0000-0010-8000-00aa00389b71");

    private readonly object _lock = new();
    private WasapiCapture? _capture;
    private WaveFormat? _inFormat;
    private int _inChannel;
    private float[] _rec = new float[48000 * 30];
    private int _recCount;
    private bool _recording;

    /// <summary>Picco del canale d'ingresso scelto (dBFS), a ogni blocco.</summary>
    public event Action<double>? LevelChanged;

    public int InputSampleRate => _inFormat?.SampleRate ?? 48000;
    public bool InputRunning => _capture != null;

    public static List<DeviceInfo> ListDevices(bool inputs)
    {
        var list = new List<DeviceInfo>();
        using var en = new MMDeviceEnumerator();
        foreach (var d in en.EnumerateAudioEndPoints(inputs ? DataFlow.Capture : DataFlow.Render, DeviceState.Active))
        {
            try
            {
                var mf = d.AudioClient.MixFormat;
                list.Add(new DeviceInfo(d.ID, d.FriendlyName, mf.Channels, mf.SampleRate));
            }
            catch
            {
                // Dispositivo non utilizzabile in questo momento: lo saltiamo
            }
        }
        return list;
    }

    public void StartInput(string deviceId, int channel)
    {
        StopInput();
        using var en = new MMDeviceEnumerator();
        var dev = en.GetDevice(deviceId);
        var cap = new WasapiCapture(dev, true, 50);
        _inFormat = cap.WaveFormat;
        _inChannel = Math.Clamp(channel, 0, _inFormat.Channels - 1);
        cap.DataAvailable += OnData;
        cap.StartRecording();
        _capture = cap;
    }

    public void StopInput()
    {
        var cap = _capture;
        _capture = null;
        if (cap == null) return;
        cap.DataAvailable -= OnData;
        try { cap.StopRecording(); } catch { /* già fermo */ }
        cap.Dispose();
    }

    private void OnData(object? sender, WaveInEventArgs e)
    {
        var fmt = _inFormat;
        if (fmt == null || e.BytesRecorded == 0) return;

        var bytes = fmt.BitsPerSample / 8;
        var frames = e.BytesRecorded / fmt.BlockAlign;
        var isFloat = fmt.Encoding == WaveFormatEncoding.IeeeFloat ||
                      (fmt is WaveFormatExtensible ext && ext.SubFormat == FloatSubType);
        var data = new float[frames];
        float peak = 0;
        for (var i = 0; i < frames; i++)
        {
            var o = i * fmt.BlockAlign + _inChannel * bytes;
            float v = bytes switch
            {
                4 when isFloat => BitConverter.ToSingle(e.Buffer, o),
                4 => BitConverter.ToInt32(e.Buffer, o) / 2147483648f,
                3 => ((e.Buffer[o] | (e.Buffer[o + 1] << 8) | ((sbyte)e.Buffer[o + 2] << 16))) / 8388608f,
                2 => BitConverter.ToInt16(e.Buffer, o) / 32768f,
                _ => 0f,
            };
            data[i] = v;
            peak = Math.Max(peak, Math.Abs(v));
        }

        lock (_lock)
        {
            if (_recording)
            {
                if (_recCount + frames > _rec.Length) Array.Resize(ref _rec, Math.Max(_rec.Length * 2, _recCount + frames));
                Array.Copy(data, 0, _rec, _recCount, frames);
                _recCount += frames;
            }
        }

        LevelChanged?.Invoke(20 * Math.Log10(peak + 1e-9));
    }

    /// <summary>
    /// Riproduce il segnale creato da <paramref name="buildProvider"/> (che riceve frequenza e canali
    /// del dispositivo d'uscita) e registra l'ingresso per tutta la durata più una coda.
    /// Restituisce la registrazione e la frequenza di campionamento d'ingresso.
    /// </summary>
    public async Task<(float[] Recording, int SampleRate)> PlayAndRecordAsync(
        string outputId, Func<int, int, ISampleProvider> buildProvider, double extraTailSeconds, CancellationToken ct)
    {
        if (_capture == null) throw new InvalidOperationException("Attiva prima l'ingresso del microfono.");

        using var en = new MMDeviceEnumerator();
        var dev = en.GetDevice(outputId);
        var mf = dev.AudioClient.MixFormat;
        var provider = buildProvider(mf.SampleRate, mf.Channels);

        using var output = new WasapiOut(dev, AudioClientShareMode.Shared, true, 100);
        var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        output.PlaybackStopped += (_, args) =>
        {
            if (args.Exception != null) done.TrySetException(args.Exception);
            else done.TrySetResult(true);
        };
        output.Init(provider);

        lock (_lock)
        {
            _recCount = 0;
            _recording = true;
        }

        try
        {
            await Task.Delay(300, ct);
            output.Play();
            using (ct.Register(() => output.Stop()))
                await done.Task;
            await Task.Delay(TimeSpan.FromSeconds(extraTailSeconds), ct);
        }
        finally
        {
            lock (_lock) _recording = false;
        }

        float[] rec;
        lock (_lock)
        {
            rec = new float[_recCount];
            Array.Copy(_rec, rec, _recCount);
        }
        return (rec, InputSampleRate);
    }

    /// <summary>Riproduce un segnale senza registrare (rumore rosa per regolare il volume).</summary>
    public async Task PlayAsync(string outputId, Func<int, int, ISampleProvider> buildProvider, CancellationToken ct)
    {
        using var en = new MMDeviceEnumerator();
        var dev = en.GetDevice(outputId);
        var mf = dev.AudioClient.MixFormat;
        using var output = new WasapiOut(dev, AudioClientShareMode.Shared, true, 100);
        var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        output.PlaybackStopped += (_, _) => done.TrySetResult(true);
        output.Init(buildProvider(mf.SampleRate, mf.Channels));
        output.Play();
        using (ct.Register(() => output.Stop()))
            await done.Task;
    }

    public void Dispose() => StopInput();
}
