using System.Runtime.InteropServices;

namespace GpuLog.Service;

internal static class AdapterCatalog
{
    public static IReadOnlyDictionary<string, string> Read()
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!OperatingSystem.IsWindows())
            return result;

        try
        {
            var iid = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
            var hr = CreateDXGIFactory1(ref iid, out var factory);
            if (hr < 0 || factory == 0)
                return result;

            try
            {
                for (uint index = 0; index < 16; index++)
                {
                    if (EnumAdapters1(factory, index, out var adapter) < 0 || adapter == 0)
                        break;
                    try
                    {
                        var desc = new DxgiAdapterDesc1();
                        if (GetDesc1(adapter, ref desc) < 0 || string.IsNullOrWhiteSpace(desc.Description))
                            continue;
                        var key = $"0x{(uint)desc.LuidHigh:X8}_0x{desc.LuidLow:X8}";
                        result[key] = desc.Description.TrimEnd('\0').Trim();
                    }
                    finally
                    {
                        Release(adapter);
                    }
                }
            }
            finally
            {
                Release(factory);
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or COMException)
        {
            return result;
        }

        return result;
    }

    private static int EnumAdapters1(nint factory, uint index, out nint adapter)
    {
        var method = Method<EnumAdapters1Delegate>(factory, 11);
        return method(factory, index, out adapter);
    }

    private static int GetDesc1(nint adapter, ref DxgiAdapterDesc1 desc)
    {
        var method = Method<GetDesc1Delegate>(adapter, 9);
        return method(adapter, ref desc);
    }

    private static void Release(nint comObject)
    {
        if (comObject != 0)
            Method<ReleaseDelegate>(comObject, 2)(comObject);
    }

    private static T Method<T>(nint comObject, int slot) where T : Delegate
    {
        var vtable = Marshal.ReadIntPtr(comObject);
        return Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(vtable, slot * IntPtr.Size));
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DxgiAdapterDesc1
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Description;
        public uint VendorId;
        public uint DeviceId;
        public uint SubSysId;
        public uint Revision;
        public nuint DedicatedVideoMemory;
        public nuint DedicatedSystemMemory;
        public nuint SharedSystemMemory;
        public uint LuidLow;
        public int LuidHigh;
        public uint Flags;
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int EnumAdapters1Delegate(nint self, uint index, out nint adapter);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetDesc1Delegate(nint self, ref DxgiAdapterDesc1 desc);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate uint ReleaseDelegate(nint self);

    [DllImport("dxgi.dll", ExactSpelling = true)]
    private static extern int CreateDXGIFactory1(ref Guid riid, out nint factory);
}
