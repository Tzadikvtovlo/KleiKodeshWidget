using System.Runtime.InteropServices;
using WinRT;

namespace KleiKodeshWidget.App.Provider;

[ComImport, ComVisible(false), InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("00000001-0000-0000-C000-000000000046")]
internal interface IClassFactory
{
    [PreserveSig]
    int CreateInstance(IntPtr pUnkOuter, ref Guid riid, out IntPtr ppvObject);

    [PreserveSig]
    int LockServer(bool fLock);
}

[ComVisible(true)]
internal sealed class ComProviderFactory<TInterface> : IClassFactory
{
    private const int CLASS_E_NOAGGREGATION = unchecked((int)0x80040110);
    private readonly Func<TInterface> _supplier;

    public ComProviderFactory(Func<TInterface> supplier)
    {
        _supplier = supplier;
    }

    public int CreateInstance(IntPtr pUnkOuter, ref Guid riid, out IntPtr ppvObject)
    {
        ppvObject = IntPtr.Zero;
        if (pUnkOuter != IntPtr.Zero) return CLASS_E_NOAGGREGATION;

        IntPtr inspectable = IntPtr.Zero;
        try
        {
            ProviderLog.Info($"CreateInstance<{typeof(TInterface).Name}> riid={riid}");
            TInterface instance = _supplier();
            inspectable = MarshalInspectable<TInterface>.FromManaged(instance);
            return Marshal.QueryInterface(inspectable, in riid, out ppvObject);
        }
        catch (Exception ex)
        {
            ProviderLog.Error($"CreateInstance<{typeof(TInterface).Name}>", ex);
            return Marshal.GetHRForException(ex);
        }
        finally
        {
            if (inspectable != IntPtr.Zero) Marshal.Release(inspectable);
        }
    }

    int IClassFactory.LockServer(bool fLock) => 0;
}
