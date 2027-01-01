using System.IO;
using Key88.Audio;
using Key88.Windows;
using System.Windows;
using System.Windows.Threading;

if (args.Contains("--window"))
{
    // Exercise the XAML, input scan, device initialization and asynchronous sample load.
    var ui = new Thread(() =>
    {
        var app = new Application();
        var window = new Key88.MainWindow { ShowActivated = false, ShowInTaskbar = false, Opacity = 0 };
        var timeout = DateTime.UtcNow.AddSeconds(30);
        var poll = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        poll.Tick += (_, _) =>
        {
            if (!window.Instrument.Text.StartsWith("Yamaha C5") && DateTime.UtcNow < timeout) return;
            poll.Stop();
            Check(window.Instrument.Text.StartsWith("Yamaha C5"), window.Instrument.Text);
            Check(window.Test.IsEnabled && window.AudioError.Text == "", "Window loaded");
            window.Close();
        };
        poll.Start();
        app.Run(window);
    });
    ui.SetApartmentState(ApartmentState.STA);
    ui.Start();
    ui.Join();
    return;
}

static void Check(bool ok, string text)
{
    if (!ok) throw new Exception(text);
    Console.WriteLine($"PASS {text}");
}

static void Exercise(Sample[,] bank)
{
    var piano = new Piano(bank);
    var block = new short[480];
    void Send(int command, int key, int value) => piano.Midi(command | (key << 8) | (value << 16));
    int Peak(int count)
    {
        int peak = 0;
        for (int i = 0; i < count; i++)
        {
            piano.Render(block);
            foreach (short s in block) peak = Math.Max(peak, Math.Abs((int)s));
        }
        return peak;
    }
    Check(Peak(1) == 0, "Silence at rest");
    for (int note = 21; note <= 108; note++)
    {
        Send(0x90, note, 93);
        if (Peak(25) == 0) throw new Exception($"Silent note {note}");
        piano.Silence();
    }
    Check(Peak(2) == 0, "88 keys and panic");
    Send(0x90, 60, 24);
    int soft = Peak(40);
    piano.Silence();
    Send(0x90, 60, 117);
    Check(soft > 0 && Peak(40) > soft, "Velocity");
    Send(0xb0, 64, 127);
    Send(0x90, 60, 0);
    Peak(160);
    Check(Peak(8) > 0, "Sustain after note-on with zero velocity");
    Send(0xb0, 64, 0);
    Peak(200);
    Check(Peak(2) == 0, "Pedal release");
    Send(0x90, 64, 90);
    Send(0x91, 64, 90);
    Send(0xb0, 120, 0);
    Check(Peak(20) > 0, "Independent channels");
    Send(0x81, 64, 0);
    Peak(200);
    Check(Peak(2) == 0, "Note-off");
    piano.ComputerKey(60, true);
    Send(0xb0, 120, 0);
    Check(Peak(25) > 0, "Computer and MIDI are independent");
    piano.ReleaseComputerKeys();
    Peak(200);
    Check(Peak(2) == 0, "Focus loss");
    for (int i = 0; i < 120; i++)
    {
        Send(0x90, 21 + i % 88, 115);
        Peak(1);
    }
    Check(Peak(10) > 0, "Voice stealing and repeated notes");
    Send(0xb0, 123, 0);
    Peak(330);
    Check(Peak(2) == 0, "All notes off");
}

var windows = PianoBank.Load();
Console.WriteLine("Windows GM");
Exercise(windows);
Console.WriteLine("MIDI inputs: " + string.Join(", ", MidiInput.List().Select(p => p.Name)));
if (args.Contains("--device"))
{
    using var wave = new WaveOutput(new Piano(windows));
    Check(wave.WaitForStart(5000), "WASAPI startup " + wave.Error);
    Thread.Sleep(300);
    int first = Volatile.Read(ref wave.FramesWritten);
    var watch = System.Diagnostics.Stopwatch.StartNew();
    Thread.Sleep(1500);
    int played = Volatile.Read(ref wave.FramesWritten) - first;
    double rate = played / (watch.Elapsed.TotalSeconds * Piano.Rate);
    Check(wave.Error == null && rate is > 0.96 and < 1.04, $"Windows output ({played} frames, {rate:P1} of real time) {wave.Error}");
}

if (Directory.Exists(Salamander.Folder) || args.Contains("--samples"))
{
    Console.WriteLine("Salamander");
    var bank = Salamander.Load(Salamander.Folder);
    var distinct = new HashSet<Sample>();
    for (int key = 21; key <= 108; key++)
        for (int velocity = 1; velocity <= 127; velocity++)
        {
            var sample = bank[key, velocity];
            if (Math.Abs(sample.Root - key) > 1) throw new Exception("Pitch mapping");
            distinct.Add(sample);
        }
    Check(distinct.Count == 480, "30 sample positions x 16 velocity layers");
    Check(distinct.All(s => s.Data.AsSpan(0, Math.Min(44100, s.Data.Length)).ContainsAnyExcept((short)0)), "No silent sample attacks");
    Exercise(bank);
    Console.WriteLine($"PCM memory: {distinct.Sum(s => s.Data.LongLength) * 2 / 1048576} MiB");
}
