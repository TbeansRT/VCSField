using System;
using System.IO;
using System.Runtime.InteropServices;

// NVAPI DRS V1 layouts from nvapi.h. Only open the profile already assigned to Ravenfield.
public static class SmoothMotion
{
    const uint Enable = 0xB0D384C0; // Smooth Motion per-application override
    const int Missing = -160;
    [DllImport("nvapi64.dll", CallingConvention = CallingConvention.Cdecl)]
    static extern IntPtr nvapi_QueryInterface(uint id);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Init();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Open(out IntPtr session);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Session(IntPtr session);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl, CharSet = CharSet.Unicode)]
    delegate int Find(IntPtr session, string exe, out IntPtr profile, ref App app);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Info(IntPtr session, IntPtr profile, ref Profile info);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Get(IntPtr session, IntPtr profile, uint id, ref Setting setting);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate int ReadLegacyOverride(IntPtr session, IntPtr profile, uint id, ref Setting setting, ref uint flags);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Set(IntPtr session, IntPtr profile, ref Setting setting);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Delete(IntPtr session, IntPtr profile, uint id);

    [StructLayout(LayoutKind.Explicit, Size = 12296)]
    struct App { [FieldOffset(0)] public uint version; }
    [StructLayout(LayoutKind.Explicit, Size = 4116)]
    struct Profile { [FieldOffset(0)] public uint version; [FieldOffset(4108)] public uint apps; }
    [StructLayout(LayoutKind.Explicit, Size = 12320)]
    struct Setting
    {
        [FieldOffset(0)] public uint version;
        [FieldOffset(4100)] public uint id;
        [FieldOffset(4104)] public uint kind;
        [FieldOffset(4108)] public uint location;
        [FieldOffset(4112)] public uint predefined;
        [FieldOffset(8220)] public uint value;
    }

    static T Api<T>(uint id) where T : class
    {
        IntPtr p = nvapi_QueryInterface(id);
        if (p == IntPtr.Zero) throw new NotSupportedException("NVAPI entry point unavailable");
        return (T)(object)Marshal.GetDelegateForFunctionPointer(p, typeof(T));
    }
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate int EnumValues(uint id, ref uint count, IntPtr values);

    // NVDRS_SETTING_VALUES_V1 has a DWORD header followed by 101 NVDRS_BINARY_SETTING-sized unions.
    static void CheckValues()
    {
        const int stride = 4100, capacity = 100, size = 12 + (1 + capacity) * stride;
        IntPtr data = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.WriteInt32(data, size | 0x10000);
            uint count = capacity;
            Check(Api<EnumValues>(0x2ec39f90)(Enable, ref count, data));
            int returned = Marshal.ReadInt32(data, 4);
            if (returned < 2 || returned > capacity || returned > count || Marshal.ReadInt32(data, 8) != 0)
                throw new NotSupportedException("Driver did not advertise a DWORD switch");
            bool off = false, on = false;
            for (int i = 0; i < returned; i++)
            {
                int value = Marshal.ReadInt32(data, 12 + (1 + i) * stride);
                off |= value == 0;
                on |= value == 1;
            }
            if (!off || !on) throw new NotSupportedException("Driver did not advertise both switch values");
        }
        finally { Marshal.FreeHGlobal(data); }
    }
    static void Check(int status)
    {
        if (status != 0) throw new InvalidOperationException("NVIDIA driver status " + status);
    }
    // -1 = read, 0 = driver default, 1 = explicitly off, 2 = explicitly on.
    internal static int ControlMode(string exe) { return AccessProfile(exe, -1, true); }
    public static int ProfileMode(string exe, int request) { return AccessProfile(exe, request, request >= 0); }

    static int AccessProfile(string exe, int request, bool requireControl)
    {
        if (UnityEngine.SystemInfo.graphicsDeviceVendorID != 0x10de ||
            UnityEngine.SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Direct3D11 ||
            !FrameGenerationMenu.SupportedGeForce(UnityEngine.SystemInfo.graphicsDeviceName))
            throw new NotSupportedException("Smooth Motion unavailable on active rendering adapter");
        if (!String.Equals(Path.GetFileName(exe), "ravenfield.exe", StringComparison.OrdinalIgnoreCase)
            || request < -1 || request > 2) throw new ArgumentException();
        Check(Api<Init>(0x0150e828)());
        try
        {
            if (requireControl) CheckValues();
            IntPtr session;
            Check(Api<Open>(0x0694d52e)(out session));
            try
            {
                Check(Api<Session>(0x375dbd6b)(session));
                IntPtr profile;
                App app = new App { version = 0x10000u + (uint)Marshal.SizeOf(typeof(App)) };
                Check(Api<Find>(0xeee566b2)(session, exe, out profile, ref app));
                Profile info = new Profile { version = 0x10000u + (uint)Marshal.SizeOf(typeof(Profile)) };
                Check(Api<Info>(0x61cd6fd6)(session, profile, ref info));
                if (info.apps != 1) throw new NotSupportedException("Expected a dedicated Ravenfield profile");
                Setting s = new Setting { version = 0x10000u + (uint)Marshal.SizeOf(typeof(Setting)) };
                int status = Api<Get>(0x73bf8338)(session, profile, Enable, ref s);
                // Older releases saved a driver-private override. Some drivers hide it from public GetSetting.
                if (status == Missing)
                {
                    IntPtr reader = nvapi_QueryInterface(0xea99498d);
                    if (reader != IntPtr.Zero)
                    {
                        uint flags = 0;
                        var read = (ReadLegacyOverride)Marshal.GetDelegateForFunctionPointer(reader, typeof(ReadLegacyOverride));
                        status = read(session, profile, Enable, ref s, ref flags);
                    }
                }
                if (status != Missing) Check(status);
                else if (!requireControl) CheckValues();
                int current = 0;
                if (status == 0 && s.location == 0 && s.predefined == 0)
                {
                    if (s.kind != 0 || s.value > 1) throw new NotSupportedException("Unknown Smooth Motion value");
                    current = (int)s.value + 1;
                }
                if (request < 0 || request == current) return current;
                if (request == 0) Check(Api<Delete>(0xe4a26362)(session, profile, Enable));
                else
                {
                    s = new Setting { version = 0x10000u + (uint)Marshal.SizeOf(typeof(Setting)), id = Enable, value = (uint)(request - 1) };
                    Check(Api<Set>(0x577dd202)(session, profile, ref s));
                }
                Check(Api<Session>(0xfcbc7e14)(session));
                return request;
            }
            finally { Api<Session>(0xdad9cff8)(session); }
        }
        finally { Api<Init>(0xd22bdd7e)(); }
    }
}
