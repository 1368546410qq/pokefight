using Godot;
using System;
using System.Collections.Generic;

namespace PokeFight.Client;

// Short mono transients are generated once per cue and reused across matches.
internal sealed class BattleSounds
{
    private readonly List<AudioStreamPlayer> _voices = [];
    private readonly Dictionary<string, AudioStreamWav> _samples = [];
    private int _next;

    public void Stop()
    {
        foreach (var player in _voices) player.Stop();
    }

    public void Play(Node parent, string cue, float pitch, float volume)
    {
        if (_voices.Count < 8)
        {
            var voice = new AudioStreamPlayer();
            parent.AddChild(voice);
            _voices.Add(voice);
        }
        if (!_samples.TryGetValue(cue, out var stream)) _samples[cue] = stream = Synthesize(cue);
        var player = _voices[_next++ % _voices.Count];
        player.Stream = stream;
        player.PitchScale = pitch;
        player.VolumeDb = volume;
        player.Play();
    }

    private static AudioStreamWav Synthesize(string cue)
    {
        const int rate = 22050;
        var data = new byte[rate / 3 * 2];
        var random = new Random(47);
        double low = 0;
        for (int i = 0; i < data.Length / 2; i++)
        {
            double t = (double)i / rate, noise = random.NextDouble() * 2 - 1;
            low += .28 * (noise - low);
            double Wave(double hz) => Math.Sin(Math.Tau * hz * t);
            double thump = Wave(69 + 128 * Math.Exp(-26 * t)) * Math.Exp(-12 * t);
            double snap = noise * Math.Exp(-85 * t);
            double signal = cue switch
            {
                "charge" => Wave(240 + 1200 * t) * Math.Sin(t * 10) * Math.Exp(-8 * t),
                "spark" => (.6 * noise + .4 * Wave(1100)) * Math.Exp(-18 * t) * Math.Cos(82 * t),
                "rush" => low * 2 * Math.Exp(-9 * t),
                "shield" => (.55 * Wave(659) + .35 * Wave(994)) * Math.Exp(-17 * t),
                "chime" => (.5 * Wave(784) + .4 * Wave(1175)) * Math.Exp(-10 * t),
                "swing" => noise * Math.Sin(t * 22) * Math.Exp(-13 * t),
                "dash" => (low * 1.4 + noise * .55) * Math.Sin(Math.Min(1, t * 8) * Math.PI) * Math.Exp(-11 * t),
                "critical" => .62 * thump + .45 * Wave(1318) * Math.Exp(-17 * t) + .6 * snap,
                "heavy" => thump + low * Math.Exp(-16 * t) + snap * .6,
                _ => .75 * Wave(168 + 175 * Math.Exp(-45 * t)) * Math.Exp(-24 * t) + .7 * snap
            };
            short sample = (short)(Math.Clamp(signal, -1, 1) * 30000 * Math.Min(1, i / 24d) * Math.Min(1, (data.Length/2 - i) / 256d));
            data[i*2] = (byte)sample;
            data[i*2+1] = (byte)(sample >> 8);
        }
        return new() { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = rate, Data = data };
    }
}
