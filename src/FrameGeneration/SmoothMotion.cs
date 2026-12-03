using System;
using System.IO;
using System.Runtime.InteropServices;

// NVAPI DRS V1 layouts from nvapi.h. Only open the profile already assigned to Ravenfield.
public static class SmoothMotion
{
    const uint Enable = 0xB0D384C0; // Smooth Motion - Enable, RTX 50 series
    const int Missing = -160;
    [DllImport("nvapi64.dll", CallingConvention = CallingConvention.Cdecl)]
    static extern IntPtr nvapi_QueryInterface(uint id);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Init();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Open(out IntPtr session);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Session(IntPtr session);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl, CharSet = CharSet.Unicode)]
    delegate int Find(IntPtr session, string exe, out IntPtr profile, ref App app);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Info(IntPtr session, IntPtr profile, ref Profile info);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Get(IntPtr session, IntPtr profile, uint id, ref Setting setting, ref uint flags);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Set(IntPtr session, IntPtr profile, ref Setting setting, uint flags, uint reserved);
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
    static void Check(int status)
    {
        if (status != 0) throw new InvalidOperationException("NVIDIA driver status " + status);
    }
    // -1 = read, 0 = driver default, 1 = explicitly off, 2 = explicitly on.
    public static int ProfileMode(string exe, int request)
    {
        if (!String.Equals(Path.GetFileName(exe), "ravenfield.exe", StringComparison.OrdinalIgnoreCase)
            || request < -1 || request > 2) throw new ArgumentException();
        Check(Api<Init>(0x0150e828)());
        try
        {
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
                uint flags = 0;
                int status = Api<Get>(0xea99498d)(session, profile, Enable, ref s, ref flags);
                if (status != Missing) Check(status);
                int current = 0;
                if (status == 0 && s.location == 0 && s.predefined == 0)
                {
                    if (s.kind != 0 || s.value > 1) throw new NotSupportedException("Unknown Smooth Motion value");
                    current = (int)s.value + 1;
                }
                if (request < 0 || request == current) return current;
                if (request == 0) Check(Api<Delete>(0xd20d29df)(session, profile, Enable));
                else
                {
                    s = new Setting { version = 0x10000u + (uint)Marshal.SizeOf(typeof(Setting)), id = Enable, value = (uint)(request - 1) };
                    Check(Api<Set>(0x8a2cf5f5)(session, profile, ref s, 0, 0));
                }
                Check(Api<Session>(0xfcbc7e14)(session));
                return request;
            }
            finally { Api<Session>(0xdad9cff8)(session); }
        }
        finally { Api<Init>(0xd22bdd7e)(); }
    }
}
