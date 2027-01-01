using System.Runtime.InteropServices;
using Key88.Audio;

namespace Key88.Windows;

internal sealed record MidiPort(uint Id, string Name);

internal sealed class MidiInput : IDisposable
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Caps
    {
        public ushort Manufacturer, Product;
        public uint Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        public uint Support;
    }

    private delegate void MidiProc(nint device, uint message, nuint instance, nuint data, nuint time);
    [DllImport("winmm")] private static extern uint midiInGetNumDevs();
    [DllImport("winmm")] private static extern uint midiInGetDevCapsW(nuint id, out Caps caps, int size);
    [DllImport("winmm")] private static extern uint midiInOpen(out nint port, uint id, MidiProc callback, nuint instance, uint mode);
    [DllImport("winmm")] private static extern uint midiInStart(nint port);
    [DllImport("winmm")] private static extern uint midiInReset(nint port);
    [DllImport("winmm")] private static extern uint midiInClose(nint port);

    private readonly MidiProc callback;
    private readonly Piano piano;
    private nint handle;

    public static MidiPort[] List()
    {
        var ports = new List<MidiPort>();
        uint count = midiInGetNumDevs();
        for (uint id = 0; id < count; id++)
            if (midiInGetDevCapsW(id, out var info, Marshal.SizeOf<Caps>()) == 0)
                ports.Add(new(id, info.Name));
        return ports.ToArray();
    }

    public MidiInput(MidiPort port, Piano piano)
    {
        this.piano = piano;
        callback = (_, message, _, data, _) =>
        {
            const uint dataMessage = 0x3c3, moreData = 0x3cc;
            if (message is dataMessage or moreData) piano.Midi((int)data);
        };
        uint error = midiInOpen(out handle, port.Id, callback, 0, 0x30000);
        if (error != 0) throw new InvalidOperationException($"MIDI недоступен (код {error}). Возможно, вход занят.");
        if (midiInStart(handle) != 0)
        {
            Dispose();
            throw new InvalidOperationException("Не удалось запустить MIDI-вход.");
        }
    }

    public void Dispose()
    {
        if (handle == 0) return;
        midiInReset(handle);
        midiInClose(handle);
        GC.KeepAlive(callback);
        handle = 0;
        piano.Silence();
    }
}
