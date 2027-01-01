using System.Runtime.InteropServices;
using Key88.Audio;

namespace Key88.Windows;

// Event-driven shared WASAPI. All COM objects live on the same audio thread.
internal sealed class WaveOutput : IDisposable
{
    private readonly AutoResetEvent ready = new(false);
    private readonly ManualResetEventSlim started = new();
    private readonly Thread thread;
    private readonly Piano piano;
    private volatile bool stopping;
    public volatile Exception? Error;
    public int FramesWritten;

    public WaveOutput(Piano piano)
    {
        this.piano = piano;
        thread = new Thread(Pump) { IsBackground = true, Priority = ThreadPriority.Highest, Name = "key88 audio" };
        thread.Start();
    }

    private unsafe void Pump()
    {
        IDeviceEnumerator? devices = null;
        IDevice? device = null;
        IAudioClient? client = null;
        IRenderClient? render = null;
        nint task = 0;
        try
        {
            devices = (IDeviceEnumerator)new DeviceEnumerator();
            devices.GetDefaultAudioEndpoint(0, 0, out device);
            device.Activate(typeof(IAudioClient).GUID, 23, 0, out client);
            var format = new Format { Tag = 1, Channels = 2, Rate = Piano.Rate, ByteRate = Piano.Rate * 4, Bits = 16, Align = 4 };
            const uint eventDriven = 0x40000, convertPcm = 0x80000000, highQuality = 0x08000000;
            client.Initialize(0, eventDriven | convertPcm | highQuality, 0, 0, ref format, 0);
            client.SetEventHandle(ready.SafeWaitHandle.DangerousGetHandle());
            client.GetBufferSize(out uint capacity);
            client.GetService(typeof(IRenderClient).GUID, out render);
            render.GetBuffer(capacity, out _);
            render.ReleaseBuffer(capacity, 2); // prefill silence
            task = AvSetMmThreadCharacteristicsW("Pro Audio", out _);
            client.Start();
            started.Set();
            while (!stopping)
            {
                if (!ready.WaitOne(1000)) throw new TimeoutException("Нет отклика от аудиоустройства.");
                if (stopping) break;
                client.GetCurrentPadding(out uint padding);
                if (padding >= capacity) continue;
                uint frames = capacity - padding;
                render.GetBuffer(frames, out nint data);
                var samples = new Span<short>((void*)data, checked((int)frames * 2));
                while (!samples.IsEmpty)
                {
                    int length = Math.Min(samples.Length, 480);
                    piano.Render(samples[..length]);
                    samples = samples[length..];
                }
                render.ReleaseBuffer(frames, 0);
                Interlocked.Add(ref FramesWritten, (int)frames);
            }
            client.Stop();
        }
        catch (Exception e) { Error = e; }
        finally
        {
            if (task != 0) AvRevertMmThreadCharacteristics(task);
            if (render != null) Marshal.ReleaseComObject(render);
            if (client != null) Marshal.ReleaseComObject(client);
            if (device != null) Marshal.ReleaseComObject(device);
            if (devices != null) Marshal.ReleaseComObject(devices);
            started.Set();
        }
    }

    public bool WaitForStart(int timeout) => started.Wait(timeout) && Error == null;

    public void Dispose()
    {
        if (stopping) return;
        stopping = true;
        ready.Set();
        thread.Join();
        ready.Dispose();
        started.Dispose();
    }

    [DllImport("avrt", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern nint AvSetMmThreadCharacteristicsW(string name, out uint index);
    [DllImport("avrt")] private static extern bool AvRevertMmThreadCharacteristics(nint task);

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    private struct Format
    {
        public ushort Tag, Channels;
        public uint Rate, ByteRate;
        public ushort Align, Bits, Extra;
    }

    // Vtable order follows mmdeviceapi.h and audioclient.h.
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class DeviceEnumerator { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDeviceEnumerator
    {
        void EnumAudioEndpoints(uint flow, uint state, out nint devices);
        void GetDefaultAudioEndpoint(uint flow, uint role, out IDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDevice
    {
        void Activate(in Guid iid, uint context, nint parameters, out IAudioClient client);
    }

    [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioClient
    {
        void Initialize(uint shareMode, uint flags, long duration, long period, ref Format format, nint session);
        void GetBufferSize(out uint frames);
        void GetStreamLatency(out long latency);
        void GetCurrentPadding(out uint frames);
        void IsFormatSupported(uint mode, nint format, out nint closest);
        void GetMixFormat(out nint format);
        void GetDevicePeriod(out long normal, out long minimum);
        void Start();
        void Stop();
        void Reset();
        void SetEventHandle(nint handle);
        void GetService(in Guid iid, out IRenderClient render);
    }

    [ComImport, Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IRenderClient
    {
        void GetBuffer(uint frames, out nint data);
        void ReleaseBuffer(uint frames, uint flags);
    }
}
