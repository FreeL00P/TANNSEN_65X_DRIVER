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
    private readonly Dictionary<IntPtr, KeyboardModel?> sources = new Dictionary<IntPtr, KeyboardModel?>();
    private readonly HashSet<int> held = new HashSet<int>();
    private KeyboardModel model = KeyboardModel.Tannsen65X;
    private bool dualMode;
    private bool active;

    private static readonly Dictionary<int, int> Leds65X = new Dictionary<int, int>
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

    private static readonly Dictionary<int, int> LedsHi75C = new Dictionary<int, int>
    {
        {0x01, 0}, {0x3B, 12}, {0x3C, 18}, {0x3D, 24}, {0x3E, 30}, {0x3F, 36}, {0x40, 42},
        {0x41, 48}, {0x42, 54}, {0x43, 60}, {0x44, 66}, {0x57, 72}, {0x58, 78},
        {0x29, 1}, {0x02, 7}, {0x03, 13}, {0x04, 19}, {0x05, 25}, {0x06, 31}, {0x07, 37},
        {0x08, 43}, {0x09, 49}, {0x0A, 55}, {0x0B, 61}, {0x0C, 67}, {0x0D, 73}, {0x0E, 79}, {0xE053, 85},
        {0x0F, 2}, {0x10, 8}, {0x11, 14}, {0x12, 20}, {0x13, 26}, {0x14, 32}, {0x15, 38},
        {0x16, 44}, {0x17, 50}, {0x18, 56}, {0x19, 62}, {0x1A, 68}, {0x1B, 74}, {0x2B, 80}, {0xE04F, 86},
        {0x3A, 3}, {0x1E, 9}, {0x1F, 15}, {0x20, 21}, {0x21, 27}, {0x22, 33}, {0x23, 39},
        {0x24, 45}, {0x25, 51}, {0x26, 57}, {0x27, 63}, {0x28, 69}, {0x1C, 81}, {0xE049, 87},
        {0x2A, 4}, {0x2C, 10}, {0x2D, 16}, {0x2E, 22}, {0x2F, 28}, {0x30, 34}, {0x31, 40},
        {0x32, 46}, {0x33, 52}, {0x34, 58}, {0x35, 64}, {0x36, 70}, {0xE048, 82}, {0xE051, 88},
        {0x1D, 5}, {0xE05B, 11}, {0x38, 17}, {0x39, 35}, {0xE038, 53}, {0xE01D, 65},
        {0xE04B, 77}, {0xE050, 83}, {0xE04D, 89}
    };

    internal void SetModel(KeyboardModel value, bool dual = false)
    {
        if (model == value && dualMode == dual) return;
        model = value;
        dualMode = dual;
        held.Clear();
        sources.Clear();
    }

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
        KeyboardModel? matched;
        if (sources.TryGetValue(device, out matched) && matched.HasValue) held.Clear();
        sources.Remove(device);
    }

    internal int GetPressedLed(IntPtr input)
    {
        KeyboardModel src;
        int led;
        return TryGetPressedKey(input, out src, out led) ? led : -1;
    }

    internal bool TryGetPressedKey(IntPtr input, out KeyboardModel sourceModel, out int led)
    {
        sourceModel = model;
        led = -1;
        if (!active) return false;
        uint size = (uint)Marshal.SizeOf(typeof(KeyboardEvent));
        KeyboardEvent data;
        uint read = GetRawInputData(input, ReadInput, out data, ref size, HeaderSize);
        if (read == UInt32.MaxValue || read < HeaderSize + 16 || data.Header.Type != Keyboard ||
            data.Header.Device == IntPtr.Zero) return false;
        var matched = MatchSource(data.Header.Device);
        if (!matched.HasValue) return false;
        sourceModel = matched.Value;
        led = ApplyScanForModel(sourceModel, data.MakeCode, data.Flags);
        return led >= 0;
    }

    internal int ApplyScan(ushort makeCode, ushort flags)
    {
        return ApplyScanForModel(model, makeCode, flags);
    }

    private int ApplyScanForModel(KeyboardModel targetModel, ushort makeCode, ushort flags)
    {
        if (makeCode == 0 || makeCode > 0x7F || (flags & ExtendedE1) != 0) return -1;
        var map = targetModel == KeyboardModel.LeobogHi75C ? LedsHi75C : Leds65X;
        int led;
        if (!map.TryGetValue(makeCode | ((flags & Extended) != 0 ? 0xE000 : 0), out led)) return -1;
        int keyToken = ((int)targetModel << 16) | led;
        if ((flags & KeyUp) != 0) { held.Remove(keyToken); return -1; }
        return held.Add(keyToken) ? led : -1;
    }

    private bool IsMatchingSource(IntPtr device)
    {
        return MatchSource(device).HasValue;
    }

    private KeyboardModel? MatchSource(IntPtr device)
    {
        KeyboardModel? result;
        if (sources.TryGetValue(device, out result)) return result;
        uint count = 0;
        if (GetRawInputDeviceInfoW(device, DeviceName, null, ref count) == UInt32.MaxValue || count < 1 || count > 1024)
            return null;
        var name = new StringBuilder((int)count);
        if (GetRawInputDeviceInfoW(device, DeviceName, name, ref count) == UInt32.MaxValue) return null;
        string path = name.ToString();
#if DIAGNOSTICS
        if (path.IndexOf("VID_5566", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            int secondHash = path.IndexOf('#', path.IndexOf('#') + 1);
            Console.WriteLine("Raw Input: {0}", secondHash > 0 ? path.Substring(0, secondHash) : "unexpected path");
        }
#endif
        if (dualMode)
        {
            if (Keyboard65X.MatchesRawInputDevice(path)) result = KeyboardModel.Tannsen65X;
            else if (KeyboardHi75C.MatchesRawInputDevice(path)) result = KeyboardModel.LeobogHi75C;
            else result = null;
        }
        else
        {
            result = KeyboardFactory.MatchesRawInputDevice(model, path) ? (KeyboardModel?)model : null;
        }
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
