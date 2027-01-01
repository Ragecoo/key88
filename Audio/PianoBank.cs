using System.IO;
using System.Text;

namespace Key88.Audio;

// Interleaved stereo PCM16. A negative loop start means natural decay.
internal sealed record Sample(short[] Data, double Root, int Rate, int LoopStart, int End);

// Read only the piano regions of the local Windows GM bank. No sample files are redistributed.
internal static class PianoBank
{
    public static Sample[,] Load()
    {
        string path = Path.Combine(Environment.SystemDirectory, "drivers", "gm.dls");
        return Read(File.ReadAllBytes(path));
    }

    private readonly record struct Chunk(string Id, int Start, int Size);

    private static Sample[,] Read(byte[] bytes)
    {
        int Int(int offset) => BitConverter.ToInt32(bytes, offset);
        int Word(int offset) => BitConverter.ToUInt16(bytes, offset);
        string Tag(int offset) => Encoding.ASCII.GetString(bytes, offset, 4);

        IEnumerable<Chunk> Children(Chunk parent)
        {
            int end = checked(parent.Start + parent.Size);
            for (int p = parent.Start; p <= end - 8;)
            {
                int start = p + 8, size = Int(p + 4);
                if (size < 0 || size > end - start) throw new InvalidDataException();
                if (Tag(p) == "LIST" && size >= 4)
                    yield return new(Tag(start), start + 4, size - 4);
                else
                    yield return new(Tag(p), start, size);
                p = start + size + (size & 1);
            }
        }

        Chunk Get(Chunk parent, string id) => Children(parent).First(c => c.Id == id);
        if (Tag(0) != "RIFF" || Tag(8) != "DLS ") throw new InvalidDataException();
        var root = new Chunk("DLS ", 12, bytes.Length - 12);
        var piano = Children(Get(root, "lins")).First(c =>
        {
            if (c.Id != "ins ") return false;
            int header = Get(c, "insh").Start;
            return Int(header + 4) == 0 && Int(header + 8) == 0;
        });

        int pool = Get(root, "ptbl").Start;
        var waves = Get(root, "wvpl");
        var notes = new Sample[128, 128];
        foreach (var region in Children(Get(piano, "lrgn")).Where(c => c.Id == "rgn "))
        {
            int range = Get(region, "rgnh").Start;
            int index = Int(Get(region, "wlnk").Start + 8);
            int offset = Int(pool + Int(pool) + index * 4);
            var wave = Children(new Chunk("pool", waves.Start + offset, waves.Size - offset)).First();
            int fmt = Get(wave, "fmt ").Start;
            if (Word(fmt) != 1 || Word(fmt + 2) != 1 || Word(fmt + 14) != 16)
                throw new InvalidDataException("Ожидались моно-семплы PCM16.");

            int info = Get(region, "wsmp").Start;
            double pitch = Word(info + 4) - BitConverter.ToInt16(bytes, info + 6) / 100.0;
            int loop = info + Int(info);
            int start = Int(loop + 8), end = checked(start + Int(loop + 12));
            var data = Get(wave, "data");
            if (Int(info + 16) != 1 || start < 0 || end <= start || end > data.Size / 2)
                throw new InvalidDataException("Некорректная петля семпла.");

            var frames = new short[(end + 1) * 2];
            for (int i = 0; i < end; i++)
                frames[2*i] = frames[2*i+1] = BitConverter.ToInt16(bytes, data.Start + i * 2);
            frames[end*2] = frames[end*2+1] = frames[start*2];
            var sample = new Sample(frames, pitch, Int(fmt + 4), start, end);
            for (int note = Word(range); note <= Word(range + 2); note++)
                for (int velocity = 1; velocity <= 127; velocity++) notes[note, velocity] = sample;
        }
        for (int key = 0; key < 128; key++)
            if (notes[key, 1] is null) throw new InvalidDataException("Неполный банк фортепиано.");
        return notes;
    }
}
