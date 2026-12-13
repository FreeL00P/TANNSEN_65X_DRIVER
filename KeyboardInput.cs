using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

internal sealed class KeyboardInput
{
    internal const int InputMessage = 0x00FF, DeviceChangeMessage = 0x00FE;
    private const uint Keyboard = 1, ReadInput = 0x10000003, DeviceName = 0x20000007;
    private const ushort KeyUp = 1, Extended = 2, ExtendedE1 = 4;
    private static readonly uint HeaderSize = (uint)Marshal.SizeOf(typeof(InputHeader));
    private readonly Dictionary<IntPtr, bool> sources = new Dictionary<IntPtr, bool>();
    private readonly HashSet<int> held = new HashSet<int>();
    private bool active;

    private static readonly Dictionary<int, int> Leds = new Dictionary<int, int>
    {
        {0x01, 0}, {0x02, 17}, {0x03, 18}, {0x04, 19}, {0x05, 20}, {0x06, 21}, {0x07, 22},
        {0x08, 23}, {0x09, 24}, {0x0A, 25}, {0x0B, 26}, {0x0C, 27}, {0x0D, 28}, {0x0E, 29},
        {0x0F, 37}, {0x10, 38}, {0x11, 39}, {0x12, 40}, {0x13, 41}, {0x14, 42}, {0x15, 43},
        {0x16, 44}, {0x17, 45}, {0x18, 46}, {0x19, 47}, {0x1A, 48}, {0x1B, 49}, {0x2B, 50}, {0xE049, 32},
        {0x3A, 58}, {0x1E, 59}, {0x1F, 60}, {0x20, 61}, {0x21, 62}, {0x22, 63}, {0x23, 64},
        {0x24, 65}, {0x25, 66}, {0x26, 67}, {0x27, 68}, {0x28, 69}, {0x1C, 71}, {0xE051, 53},
        {0x2A, 76}, {0x2C, 78}, {0x2D, 79}, {0x2E, 80}, {0x2F, 81}, {0x30, 82}, {0x31, 83},
        {0x32, 84}, {0x33, 85}, {0x34, 86}, {0x35, 87}, {0x36, 89}, {0xE048, 90},
        {0x1D, 95}, {0xE05B, 96}, {0x38, 97}, {0x39, 98}, {0xE038, 99}, {0xE01D, 103},
        {0xE04B, 104}, {0xE050, 105}, {0xE04D, 106}
    };

    internal bool Active { get { return active; } }

    internal void Start(IntPtr window)
    {
        if (active) return;
        Register(window, 0x2100); // Receive keyboard input in the background and track device removal.
        active = true;
    }

    internal void Stop()
    {
        if (!active) return;
        active = false;
        held.Clear();
        sources.Clear();
        RegisterRawInputDevices(new[] { new InputRegistration { UsagePage = 1, Usage = 6, Flags = 1 } }, 1,
            (uint)Marshal.SizeOf(typeof(InputRegistration)));
    }

    private static void Register(IntPtr window, uint flags)
    {
        var registration = new InputRegistration { UsagePage = 1, Usage = 6, Flags = flags, Window = window };
        if (!RegisterRawInputDevices(new[] { registration }, 1, (uint)Marshal.SizeOf(typeof(InputRegistration))))
            throw new Win32Exception();
    }

    internal void DeviceChanged(IntPtr device)
    {
        if (!active) return;
        bool matched;
        if (sources.TryGetValue(device, out matched) && matched) held.Clear();
        sources.Remove(device);
    }

    internal int GetPressedLed(IntPtr input)
    {
        if (!active) return -1;
        uint size = (uint)Marshal.SizeOf(typeof(KeyboardEvent));
        KeyboardEvent data;
        uint read = GetRawInputData(input, ReadInput, out data, ref size, HeaderSize);
        if (read == UInt32.MaxValue || read < HeaderSize + 16 || data.Header.Type != Keyboard ||
            data.Header.Device == IntPtr.Zero || !IsMatchingSource(data.Header.Device)) return -1;

        return ApplyScan(data.MakeCode, data.Flags);
    }

    internal int ApplyScan(ushort makeCode, ushort flags)
    {
        if (makeCode == 0 || makeCode > 0x7F || (flags & ExtendedE1) != 0) return -1;
        int led;
        if (!Leds.TryGetValue(makeCode | ((flags & Extended) != 0 ? 0xE000 : 0), out led)) return -1;
        if ((flags & KeyUp) != 0) { held.Remove(led); return -1; }
        return held.Add(led) ? led : -1;
    }

    private bool IsMatchingSource(IntPtr device)
    {
        bool result;
        if (sources.TryGetValue(device, out result)) return result;
        uint count = 0;
        if (GetRawInputDeviceInfoW(device, DeviceName, null, ref count) == UInt32.MaxValue || count < 1 || count > 1024)
            return false;
        var name = new StringBuilder((int)count);
        if (GetRawInputDeviceInfoW(device, DeviceName, name, ref count) == UInt32.MaxValue) return false;
#if DIAGNOSTICS
        if (name.ToString().IndexOf("VID_5566", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            string path = name.ToString();
            int secondHash = path.IndexOf('#', path.IndexOf('#') + 1);
            Console.WriteLine("Raw Input: {0}", secondHash > 0 ? path.Substring(0, secondHash) : "unexpected path");
        }
#endif
        result = Keyboard65X.MatchesRawInputDevice(name.ToString());
        sources[device] = result;
        return result;
    }

#if DIAGNOSTICS
    internal int Count65XSources()
    {
        uint count = 0, size = (uint)Marshal.SizeOf(typeof(InputDevice));
        if (GetRawInputDeviceList(null, ref count, size) == UInt32.MaxValue) throw new Win32Exception();
        var devices = new InputDevice[count];
        uint received = GetRawInputDeviceList(devices, ref count, size);
        if (received == UInt32.MaxValue) throw new Win32Exception();
        Console.WriteLine("Raw Input inventory: {0} devices.", received);
        int matches = 0;
        for (int i = 0; i < received; i++)
            if (devices[i].Type == Keyboard && IsMatchingSource(devices[i].Handle)) matches++;
        return matches;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct InputDevice { public IntPtr Handle; public uint Type; }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetRawInputDeviceList([Out] InputDevice[] devices, ref uint count, uint size);
#endif

    [StructLayout(LayoutKind.Sequential)]
    private struct InputRegistration
    {
        public ushort UsagePage, Usage;
        public uint Flags;
        public IntPtr Window;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct InputHeader
    {
        public uint Type, Size;
        public IntPtr Device, WParam;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardEvent
    {
        public InputHeader Header;
        public ushort MakeCode, Flags, Reserved, VirtualKey;
        public uint Message, ExtraInformation;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterRawInputDevices(InputRegistration[] devices, uint count, uint size);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetRawInputData(IntPtr handle, uint command, out KeyboardEvent data, ref uint size, uint headerSize);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern uint GetRawInputDeviceInfoW(IntPtr device, uint command, StringBuilder data, ref uint size);
}
