// Deck / Audio - the Windows calls: list the sound devices and choose the default one.
//
// Listing uses the documented MMDevice API. Changing the default uses IPolicyConfig, an
// interface of Windows that Microsoft never documented but that has been the same since
// Windows 7; it is what the Sound control panel itself uses, and what SoundSwitch
// (github.com/Belphemur/SoundSwitch) uses. Nothing here was copied from SoundSwitch.
//
// All calls run on the UI thread. COM methods return their HRESULT instead of throwing, and
// every COM object is released as soon as it has been used.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace Deck
{
    class AudioDevice
    {
        public string Id = "", Name = "";
        public bool Default;   // the default device for the Console role (what Windows calls "Default Device")
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class MMDeviceEnumeratorClass { }

    [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")]
    class PolicyConfigClientClass { }

    // The methods of each interface are in the order of the Windows headers: COM finds a
    // method by its position, so the ones Deck never calls are declared too.

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IMMDeviceCollection devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
        [PreserveSig] int RegisterEndpointNotificationCallback(IntPtr client);
        [PreserveSig] int UnregisterEndpointNotificationCallback(IntPtr client);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int Item(uint index, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int context, IntPtr activationParams, out IntPtr instance);
        [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore properties);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetState(out int state);
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index, out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
        [PreserveSig] int SetValue(ref PropertyKey key, ref PropVariant value);
        [PreserveSig] int Commit();
    }

    // Only SetDefaultEndpoint is called. The others hold their place; their parameters are not
    // the real ones and they must never be called.
    [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPolicyConfig
    {
        [PreserveSig] int GetMixFormat(IntPtr a, IntPtr b);
        [PreserveSig] int GetDeviceFormat(IntPtr a, int b, IntPtr c);
        [PreserveSig] int ResetDeviceFormat(IntPtr a);
        [PreserveSig] int SetDeviceFormat(IntPtr a, IntPtr b, IntPtr c);
        [PreserveSig] int GetProcessingPeriod(IntPtr a, int b, IntPtr c, IntPtr d);
        [PreserveSig] int SetProcessingPeriod(IntPtr a, IntPtr b);
        [PreserveSig] int GetShareMode(IntPtr a, IntPtr b);
        [PreserveSig] int SetShareMode(IntPtr a, IntPtr b);
        [PreserveSig] int GetPropertyValue(IntPtr a, IntPtr b, IntPtr c);
        [PreserveSig] int SetPropertyValue(IntPtr a, IntPtr b, IntPtr c);
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string deviceId, int role);
        [PreserveSig] int SetEndpointVisibility([MarshalAs(UnmanagedType.LPWStr)] string deviceId, int visible);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PropertyKey
    {
        public Guid Format;
        public uint Id;
    }

    // PROPVARIANT: a type tag, then the value. 16 bytes on 32-bit Windows, 24 on 64-bit; the
    // larger size is declared so Windows never writes past it. For a string the value is a pointer.
    [StructLayout(LayoutKind.Explicit, Size = 24)]
    struct PropVariant
    {
        [FieldOffset(0)] public ushort Type;
        [FieldOffset(8)] public IntPtr Pointer;
    }

    static class AudioApi
    {
        public const int Render = 0, Capture = 1;                      // EDataFlow: playback, recording
        public const int Console = 0, Multimedia = 1, Communications = 2;   // ERole
        const int ActiveDevices = 1;                                   // DEVICE_STATE_ACTIVE
        const int ReadOnly = 0;                                        // STGM_READ
        const ushort StringType = 31;                                  // VT_LPWSTR

        [DllImport("ole32.dll")] static extern int PropVariantClear(ref PropVariant value);

        static void Release(object com)
        {
            try { if (com != null) Marshal.ReleaseComObject(com); } catch { }
        }

        // The active devices of one kind (Render or Capture), sorted by name. Throws when
        // Windows' audio service can't be reached.
        public static List<AudioDevice> List(int flow)
        {
            List<AudioDevice> list = new List<AudioDevice>();
            IMMDeviceEnumerator all = (IMMDeviceEnumerator)new MMDeviceEnumeratorClass();
            try
            {
                // No default device (none plugged in) is not an error: the id just stays empty.
                string defaultId = "";
                IMMDevice current;
                if (all.GetDefaultAudioEndpoint(flow, Console, out current) == 0 && current != null)
                {
                    try
                    {
                        string id;
                        if (current.GetId(out id) == 0 && id != null) defaultId = id;
                    }
                    finally { Release(current); }
                }

                IMMDeviceCollection devices;
                int result = all.EnumAudioEndpoints(flow, ActiveDevices, out devices);
                if (result != 0 || devices == null) Marshal.ThrowExceptionForHR(result != 0 ? result : unchecked((int)0x80004005));
                try
                {
                    uint count;
                    if (devices.GetCount(out count) != 0) count = 0;
                    for (uint i = 0; i < count; i++)
                    {
                        IMMDevice device;
                        if (devices.Item(i, out device) != 0 || device == null) continue;
                        try
                        {
                            string id;
                            if (device.GetId(out id) != 0 || string.IsNullOrEmpty(id)) continue;
                            AudioDevice d = new AudioDevice();
                            d.Id = id;
                            d.Name = FriendlyName(device);
                            d.Default = string.Equals(id, defaultId, StringComparison.OrdinalIgnoreCase);
                            list.Add(d);
                        }
                        finally { Release(device); }
                    }
                }
                finally { Release(devices); }
            }
            finally { Release(all); }
            list.Sort(delegate(AudioDevice a, AudioDevice b)
            {
                int byName = string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
                return byName != 0 ? byName : string.CompareOrdinal(a.Id, b.Id);
            });
            return list;
        }

        // The name Windows shows for a device: "Speakers (Realtek Audio)".
        static string FriendlyName(IMMDevice device)
        {
            string name = "";
            IPropertyStore store;
            if (device.OpenPropertyStore(ReadOnly, out store) != 0 || store == null) return name;
            try
            {
                PropertyKey key;
                key.Format = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0");   // PKEY_Device_FriendlyName
                key.Id = 14;
                PropVariant value;
                if (store.GetValue(ref key, out value) == 0)
                {
                    if (value.Type == StringType && value.Pointer != IntPtr.Zero) name = Marshal.PtrToStringUni(value.Pointer) ?? "";
                    PropVariantClear(ref value);
                }
            }
            finally { Release(store); }
            return name;
        }

        // Makes the device the default for one role. Returns Windows' result: 0 when it worked.
        public static int SetDefault(string id, int role)
        {
            IPolicyConfig config = (IPolicyConfig)new PolicyConfigClientClass();
            try { return config.SetDefaultEndpoint(id, role); }
            finally { Release(config); }
        }

        // Makes the device the default for sound in general (the Console and Multimedia roles)
        // and, when communications is set, for calls too. Returns the first failure, or 0.
        public static int SetDefault(string id, bool communications)
        {
            IPolicyConfig config = (IPolicyConfig)new PolicyConfigClientClass();
            try
            {
                int result = config.SetDefaultEndpoint(id, Console);
                if (result != 0) return result;
                result = config.SetDefaultEndpoint(id, Multimedia);
                if (result != 0 || !communications) return result;
                return config.SetDefaultEndpoint(id, Communications);
            }
            finally { Release(config); }
        }

        // For the self check: what Deck sees, and whether the call that changes the default
        // works. It is made with the device that already is the default, so nothing changes.
        public static string SelfCheck()
        {
            StringBuilder report = new StringBuilder();
            try
            {
                List<AudioDevice> playback = List(Render);
                report.AppendLine("playback devices: " + playback.Count);
                AudioDevice current = null;
                foreach (AudioDevice d in playback)
                {
                    report.AppendLine("  " + (d.Default ? "[default] " : "          ") + d.Name + "  (id ..." + Tail(d.Id) + ")");
                    if (d.Default) current = d;
                }
                List<AudioDevice> recording = List(Capture);
                report.AppendLine("recording devices: " + recording.Count);
                foreach (AudioDevice d in recording) report.AppendLine("  " + (d.Default ? "[default] " : "          ") + d.Name + "  (id ..." + Tail(d.Id) + ")");

                if (current == null) report.AppendLine("set default: not tried, there is no default playback device");
                else
                {
                    int result = SetDefault(current.Id, Console);
                    report.AppendLine("set default (to the device that already is the default): result 0x" + result.ToString("X8") + (result == 0 ? " = ok" : " = FAILED"));
                    bool same = false;
                    foreach (AudioDevice d in List(Render)) if (d.Default && d.Id == current.Id) same = true;
                    report.AppendLine("default afterwards: " + (same ? "unchanged" : "CHANGED"));
                }
            }
            catch (Exception ex) { report.AppendLine("FAILED: " + ex.GetType().Name + ": " + ex.Message); }
            return report.ToString();
        }

        static string Tail(string id) { return id.Length > 8 ? id.Substring(id.Length - 8) : id; }
    }
}
