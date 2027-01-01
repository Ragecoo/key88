using System.Collections.Concurrent;

namespace Key88.Audio;

// Only the output thread touches voices. MIDI callbacks just enqueue short messages.
internal sealed class Piano(Sample[,] samples)
{
    private volatile Sample[,] bank = samples;
    public void SetBank(Sample[,] next) => bank = next;
    public const int Rate = 48000;
    public const int Polyphony = 64;
    private readonly ConcurrentQueue<int> messages = new();
    private const int LocalSource = 1 << 24;
    private readonly bool[] pedals = new bool[18];
    private readonly Voice[] voices = new Voice[Polyphony];
    private volatile float volume = 0.65f;
    private float gain;

    public float Volume { get => volume; set => volume = Math.Clamp(value, 0, 1); }
    public void Midi(int packed)
    {
        if ((packed & 0xf0) is 0x80 or 0x90 or 0xb0) messages.Enqueue(packed & 0xffffff);
    }
    public void ComputerKey(int key, bool down) =>
        messages.Enqueue(LocalSource | (down ? 0x90 : 0x80) | (key << 8) | (88 << 16));
    public void TestKey(bool down) =>
        messages.Enqueue(LocalSource | (down ? 0x91 : 0x81) | (60 << 8) | (88 << 16));
    public void ReleaseComputerKeys() => messages.Enqueue(LocalSource | 0xb0 | (123 << 8));
    public void Silence() => messages.Enqueue(-1);

    private struct Voice
    {
        public Sample? Sample;
        public int Channel, Key;
        public bool Held, Released;
        public double Position, Step;
        public float Level, Decay, Release, Tone, Left, Right;
    }

    private void Start(int channel, int key, int velocity)
    {
        int slot = 0;
        float lowest = float.MaxValue;
        for (int i = 0; i < voices.Length; i++)
        {
            ref var old = ref voices[i];
            if (old.Sample is not null && old.Key == key && old.Channel == channel)
            {
                old.Held = false;
                old.Released = true;
            }
            float score = old.Sample is null ? -1 : old.Level + (old.Held ? 1 : 0);
            if (score < lowest) (slot, lowest) = (i, score);
        }

        var sample = bank[key, velocity];
        bool natural = sample.LoopStart < 0;
        float force = velocity / 127f;
        double scale = Math.Pow(2, (key - 60) / 36.0);
        voices[slot] = new Voice
        {
            Channel = channel, Key = key, Held = true, Sample = sample,
            Step = sample.Rate * Math.Pow(2, (key - sample.Root) / 12.0) / Rate,
            Level = natural ? 0.86f * MathF.Pow(force, 0.73f) : 0.48f * force * (0.45f + 0.55f * force),
            Tone = natural ? 1 : Math.Clamp((0.18f + 0.64f * force) * (float)scale, 0.12f, 1),
            Decay = natural ? 1 : (float)Math.Exp(-1.05 * scale / Rate),
            Release = (float)Math.Exp(-15 * Math.Sqrt(scale) / Rate)
        };
    }

    private void Handle(int message)
    {
        if (message == -1)
        {
            Array.Clear(voices);
            Array.Clear(pedals);
            return;
        }

        int type = message & 0xf0, channel = (message & 15) + ((message & LocalSource) != 0 ? 16 : 0);
        int key = (message >> 8) & 127, value = (message >> 16) & 127;
        if (type == 0x90 && value > 0)
        {
            Start(channel, key, value);
            return;
        }

        bool off = type is 0x80 or 0x90;
        if (!off)
        {
            if (type != 0xb0 || key is not (64 or 120 or 121 or 123)) return;
            if (key is 64 or 121) pedals[channel] = key == 64 && value >= 64;
        }

        foreach (ref var v in voices.AsSpan())
        {
            if (v.Sample is null || v.Channel != channel) continue;
            if (!off && key == 120) { v = default; continue; }
            if (off ? v.Key == key : key == 123) v.Held = false;
            if (!v.Held && !pedals[channel]) v.Released = true;
        }
    }

    public void Render(Span<short> output)
    {
        while (messages.TryDequeue(out int message)) Handle(message);
        Span<float> mix = stackalloc float[output.Length];
        mix.Clear();
        foreach (ref var v in voices.AsSpan())
        {
            if (v.Sample is not { } sample) continue;
            float decay = v.Released ? v.Release : v.Decay;
            for (int i = 0; i < mix.Length; i += 2)
            {
                int frame = (int)v.Position;
                float t = (float)(v.Position - frame);
                int p = frame * 2;
                var data = sample.Data;
                float l = data[p] + (data[p+2] - data[p]) * t;
                float r = data[p+1] + (data[p+3] - data[p+1]) * t;
                v.Left += v.Tone * (l - v.Left);
                v.Right += v.Tone * (r - v.Right);
                mix[i] += v.Left * v.Level;
                mix[i+1] += v.Right * v.Level;
                v.Level *= decay;
                if (v.Level < 0.00005f) { v = default; break; }
                v.Position += v.Step;
                if (v.Position >= sample.End)
                {
                    if (sample.LoopStart < 0) { v = default; break; }
                    v.Position -= sample.End - sample.LoopStart;
                }
            }
        }
        float target = volume;
        for (int i = 0; i < mix.Length; i++)
        {
            gain += (target - gain) * 0.01f;
            float x = mix[i] * gain / 32768f;
            output[i] = (short)(32767f * x / MathF.Sqrt(1 + x * x));
        }
    }
}
