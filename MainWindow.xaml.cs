using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Key88.Audio;
using Key88.Windows;

namespace Key88;

public partial class MainWindow : Window
{
    private readonly Piano piano;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private MidiInput? input;
    private WaveOutput? output;
    private MidiPort[] devices = [];
    private static readonly Key[] Keys =
        [Key.A, Key.W, Key.S, Key.E, Key.D, Key.F, Key.T, Key.G, Key.Y, Key.H, Key.U, Key.J, Key.K];

    [STAThread]
    public static void Main()
    {
        try { new Application().Run(new MainWindow()); }
        catch (Exception ex) { MessageBox.Show(ex.Message, "key88", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    public MainWindow()
    {
        InitializeComponent();
        piano = new Piano(PianoBank.Load());
        Volume.ValueChanged += (_, e) => piano.Volume = (float)e.NewValue / 100;
        PreviewKeyDown += OnComputerKey;
        PreviewKeyUp += OnComputerKey;
        Deactivated += (_, _) => piano.ReleaseComputerKeys();
        Loaded += Start;
        timer.Tick += (_, _) =>
        {
            if (!Ports.IsDropDownOpen) Scan(false);
            if (output?.Error is { } error)
            {
                output.Dispose();
                output = null;
                Test.IsEnabled = false;
                AudioError.Text = $"Проверьте динамики и нажмите «Обновить». {error.Message}";
            }
        };
        Closed += (_, _) =>
        {
            timer.Stop();
            input?.Dispose();
            output?.Dispose();
        };
    }

    private void OnComputerKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && e.IsDown) piano.Silence();
        int index = Array.IndexOf(Keys, e.Key);
        if (index < 0 || (e.IsDown && (Keyboard.Modifiers != ModifierKeys.None || Ports.IsDropDownOpen))) return;
        if (!e.IsRepeat) piano.ComputerKey(60 + index, e.IsDown);
        e.Handled = true;
    }

    private async void Start(object sender, RoutedEventArgs e)
    {
        OpenOutput();
        Scan(true);
        timer.Start();
        if (!Directory.Exists(Salamander.Folder))
        {
            Instrument.Text = "Фортепиано Windows";
            return;
        }
        Instrument.Text = "Загружается Yamaha C5… Пока доступно фортепиано Windows.";
        try
        {
            var bank = await Task.Run(() => Salamander.Load(Salamander.Folder));
            piano.SetBank(bank);
            Instrument.Text = "Yamaha C5 · Salamander Grand Piano V3\nAlexander Holm · CC BY 3.0";
        }
        catch (Exception ex)
        {
            Instrument.Text = $"Фортепиано Windows. Банк Yamaha недоступен. {ex.Message}";
        }
    }

    private void OpenOutput()
    {
        output?.Dispose();
        output = null;
        piano.Silence();
        try
        {
            output = new WaveOutput(piano);
            AudioError.Text = "";
        }
        catch (InvalidOperationException ex)
        {
            AudioError.Text = ex.Message + " Проверьте динамики и нажмите «Обновить».";
        }
        Test.IsEnabled = output != null;
    }

    private void Refresh(object sender, RoutedEventArgs e)
    {
        OpenOutput();
        Scan(true);
    }

    private void Scan(bool force)
    {
        var available = MidiInput.List();
        if (!force && available.SequenceEqual(devices)) return;
        var previous = Ports.SelectedItem as MidiPort;
        devices = available;
        Ports.SelectedIndex = -1;
        Ports.ItemsSource = devices;
        Ports.SelectedItem = available.FirstOrDefault(x => x == previous)
            ?? available.FirstOrDefault(x => x.Name == previous?.Name)
            ?? available.FirstOrDefault();
        if (available.Length == 0) Status.Text = "MIDI не найден. Можно играть на ПК — A W S E D F T G Y H U J K.";
    }

    private void SelectPort(object sender, SelectionChangedEventArgs e)
    {
        input?.Dispose();
        input = null;
        if (Ports.SelectedItem is not MidiPort selected) return;
        try
        {
            input = new MidiInput(selected, piano);
            Status.Text = "Подключено. Можно играть.";
        }
        catch (InvalidOperationException ex) { Status.Text = ex.Message; }
    }

    private async void TestNote(object sender, RoutedEventArgs e)
    {
        Test.IsEnabled = false;
        piano.TestKey(true);
        await Task.Delay(750);
        piano.TestKey(false);
        Test.IsEnabled = output != null;
    }

    private void Silence(object sender, RoutedEventArgs e) => piano.Silence();
}
