using System.IO;
using System.Runtime.InteropServices;

namespace Key88.Audio;

// Salamander Grand Piano V3 by Alexander Holm, CC BY 3.0.
// Velocity boundaries and pitch centers from the FreePats 44.1 kHz SFZ mapping.
internal static class Salamander
{
    private static readonly int[] MaxVelocity = [26,34,36,43,46,50,56,64,72,80,88,96,104,112,120,127];
    private static readonly string[] Pitches = ["C","D#","F#","A"];

    public static string Folder
    {
        get
        {
            string root = AppContext.BaseDirectory;
            for (var dir = new DirectoryInfo(root); dir != null; dir = dir.Parent)
            {
                if (File.Exists(Path.Combine(dir.FullName, "key88.csproj")))
                {
                    root = dir.FullName;
                    break;
                }
            }
            return Path.Combine(root, "Sounds", "SalamanderGrandPianoV3_44.1khz16bit", "44.1khz16bit");
        }
    }

    public static Sample[,] Load(string folder)
    {
        var bank = new Sample[128,128];
        for (int root = 21; root <= 108; root += 3)
        {
            string name = Pitches[root % 12 / 3] + (root / 12 - 1);
            int low = root == 21 ? 0 : root - 1;
            int high = root == 108 ? 127 : root + 1;
            int first = 1;
            for (int layer = 0; layer < MaxVelocity.Length; layer++)
            {
                var sample = ReadWave(Path.Combine(folder, $"{name}v{layer+1}.wav"), root);
                for (int key = low; key <= high; key++)
                    for (int v = first; v <= MaxVelocity[layer]; v++) bank[key,v] = sample;
                first = MaxVelocity[layer] + 1;
            }
        }
        return bank;
    }

    private static Sample ReadWave(string path, int key)
    {
        using var stream = File.OpenRead(path);
        using var reader = new BinaryReader(stream);
        bool pcm = false;
        if (reader.ReadUInt32() != 0x46464952) throw new InvalidDataException(path);
        stream.Position = 8;
        if (reader.ReadUInt32() != 0x45564157) throw new InvalidDataException(path);
        while (stream.Position + 8 <= stream.Length)
        {
            uint tag = reader.ReadUInt32();
            int size = reader.ReadInt32();
            long end = stream.Position + size;
            if (size < 0 || end > stream.Length) break;
            if (tag == 0x20746d66 && size >= 16) // fmt
            {
                pcm = reader.ReadInt16() == 1 && reader.ReadInt16() == 2 && reader.ReadInt32() == 44100;
                stream.Position += 6;
                pcm &= reader.ReadInt16() == 16;
            }
            if (tag == 0x61746164 && pcm && size is > 0 and <= 16000000 && size % 4 == 0) // data
            {
                var buffer = new short[size / 2 + 2];
                stream.ReadExactly(MemoryMarshal.AsBytes(buffer.AsSpan(0, size / 2)));
                return new(buffer, key, 44100, -1, size / 4);
            }
            stream.Position = end + (size & 1);
        }
        throw new InvalidDataException($"Проверьте файл {Path.GetFileName(path)}.");
    }
}
