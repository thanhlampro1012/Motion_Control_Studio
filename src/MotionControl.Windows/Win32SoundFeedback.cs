using MotionControl.Core.Interfaces;

namespace MotionControl.Windows;

/// <summary>
/// Pure in-memory PCM WAV chime generator played asynchronously via Win32 winmm.dll PlaySound(SND_MEMORY | SND_ASYNC).
/// Zero disk writes, zero third-party audio libraries, strict opt-in (default OFF).
/// </summary>
public sealed class Win32SoundFeedback : ISoundFeedbackPort
{
    private readonly byte[] _onChimeWav;
    private readonly byte[] _offChimeWav;
    private readonly byte[] _actionTickWav;

    public Win32SoundFeedback()
    {
        _onChimeWav = BuildTwoToneWav(freq1Hz: 523.25, freq2Hz: 659.25, noteMs: 58, amplitude: 0.16);
        _offChimeWav = BuildTwoToneWav(freq1Hz: 587.33, freq2Hz: 440.00, noteMs: 58, amplitude: 0.15);
        _actionTickWav = BuildSoftTickWav(freqHz: 880.0, durationMs: 28, amplitude: 0.11);
    }

    public void PlayMasterOn() => TryPlay(_onChimeWav);
    public void PlayMasterOff() => TryPlay(_offChimeWav);
    public void PlayActionTick() => TryPlay(_actionTickWav);

    private static void TryPlay(byte[] wavBytes)
    {
        try
        {
            _ = NativeWin32.PlaySound(
                wavBytes,
                nint.Zero,
                NativeWin32.SND_MEMORY | NativeWin32.SND_ASYNC | NativeWin32.SND_NODEFAULT);
        }
        catch
        {
            // Ignore audio hardware absence or mute failure
        }
    }

    private static byte[] BuildTwoToneWav(double freq1Hz, double freq2Hz, int noteMs, double amplitude)
    {
        const int sampleRate = 44100;
        var noteSamples = sampleRate * noteMs / 1000;
        var totalSamples = noteSamples * 2;
        var pcm = new short[totalSamples];

        for (var i = 0; i < totalSamples; i++)
        {
            var second = i >= noteSamples;
            var localIdx = second ? i - noteSamples : i;
            var freq = second ? freq2Hz : freq1Hz;
            var t = localIdx / (double)sampleRate;
            var u = localIdx / (double)noteSamples;
            // Smooth raised-cosine attack & gentle exponential release
            var env = Math.Sin(Math.Min(1.0, u * 6.0) * (Math.PI * 0.5)) * Math.Exp(-3.2 * u);
            var wave = Math.Sin(2.0 * Math.PI * freq * t) + 0.18 * Math.Sin(4.0 * Math.PI * freq * t);
            var val = Math.Clamp(wave * env * amplitude, -0.95, 0.95);
            pcm[i] = (short)(val * short.MaxValue);
        }

        return EncodeMono16BitWav(pcm, sampleRate);
    }

    private static byte[] BuildSoftTickWav(double freqHz, int durationMs, double amplitude)
    {
        const int sampleRate = 44100;
        var totalSamples = sampleRate * durationMs / 1000;
        var pcm = new short[totalSamples];

        for (var i = 0; i < totalSamples; i++)
        {
            var t = i / (double)sampleRate;
            var u = i / (double)totalSamples;
            var env = Math.Sin(Math.Min(1.0, u * 10.0) * (Math.PI * 0.5)) * Math.Exp(-6.5 * u);
            var wave = Math.Sin(2.0 * Math.PI * freqHz * t);
            var val = Math.Clamp(wave * env * amplitude, -0.95, 0.95);
            pcm[i] = (short)(val * short.MaxValue);
        }

        return EncodeMono16BitWav(pcm, sampleRate);
    }

    private static byte[] EncodeMono16BitWav(short[] samples, int sampleRate)
    {
        var dataBytes = samples.Length * 2;
        using var ms = new MemoryStream(44 + dataBytes);
        using var bw = new BinaryWriter(ms);
        bw.Write("RIFF"u8);
        bw.Write(36 + dataBytes);
        bw.Write("WAVE"u8);
        bw.Write("fmt "u8);
        bw.Write(16);
        bw.Write((short)1); // PCM
        bw.Write((short)1); // Mono
        bw.Write(sampleRate);
        bw.Write(sampleRate * 2);
        bw.Write((short)2);
        bw.Write((short)16);
        bw.Write("data"u8);
        bw.Write(dataBytes);
        foreach (var s in samples)
        {
            bw.Write(s);
        }
        return ms.ToArray();
    }
}
