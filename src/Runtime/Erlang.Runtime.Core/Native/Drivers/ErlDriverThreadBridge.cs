using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Erlang;

// Loaded only inside the dedicated host. Full callback table must retain this
// SafeHandle until all images and invocations drain, then explicitly close FLS
// services before allowing FreeLibrary. Delegates alone do not root a native DLL.
internal sealed class ErlDriverThreadBridge : SafeHandle
{
    private readonly ErlDriverNativeThreads threads;
    private readonly Func<ulong, ErlDriverImage> image;
    private readonly Action<Exception> fault;
    private readonly ErlDriverThreadBridgeTypes.Reserve reserve;
    private readonly ErlDriverThreadBridgeTypes.Publish publish;
    private readonly ErlDriverThreadBridgeTypes.Abort abort;
    private readonly ErlDriverThreadBridgeTypes.ExchangeOwner exchange;
    private readonly ErlDriverThreadBridgeTypes.Callbacks callbacks;
    private readonly ErlDriverThreadBridgeTypes.Close close;
    private readonly TaskCompletionSource<bool> closeRequested = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Task closeTask;
    private bool servicesClosed;
    private Exception? closeFailure;
    private Exception? reportingFailure;

    internal ErlDriverThreadBridge(
        string path,
        string expectedSha256,
        ErlDriverNativeThreads threads,
        Func<ulong, ErlDriverImage> image,
        Action<Exception> fault
    )
        : base(nint.Zero, true)
    {
        this.threads = threads;
        this.image = image;
        this.fault = fault;
        bool suppress = !ExecutionContext.IsFlowSuppressed();
        AsyncFlowControl flow = default;
        try
        {
            if (suppress) flow = ExecutionContext.SuppressFlow();
            closeTask = CloseCore();
        }
        finally
        {
            if (suppress) flow.Undo();
        }
        using var source = new FileStream(
            Path.GetFullPath(path),
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read
        );
        if (!Convert.ToHexString(SHA256.HashData(source)).Equals(expectedSha256, StringComparison.Ordinal))
            throw new InvalidDataException(ErlDriverThreadBridgeNames.InvalidBinary);
        nint library = NativeLibrary.Load(Path.GetFullPath(path));
        bool safeToFree = true;
        try
        {
            exchange = Export<ErlDriverThreadBridgeTypes.ExchangeOwner>(library, ErlDriverThreadBridgeNames.ExchangeOwner);
            callbacks = Export<ErlDriverThreadBridgeTypes.Callbacks>(library, ErlDriverThreadBridgeNames.Callbacks);
            close = Export<ErlDriverThreadBridgeTypes.Close>(library, ErlDriverThreadBridgeNames.Close);
            var configure = Export<ErlDriverThreadBridgeTypes.Configure>(library, ErlDriverThreadBridgeNames.Configure);
            reserve = Reserve;
            publish = Publish;
            abort = Abort;
            int result = configure(reserve, publish, abort);
            if (result != 0)
            {
                int cleanup = close();
                if (cleanup != 0)
                {
                    // Do not unmap an image which may still own FLS callback addresses.
                    safeToFree = false;
                    throw new AggregateException(new System.ComponentModel.Win32Exception(result), new System.ComponentModel.Win32Exception(cleanup));
                }
                throw new System.ComponentModel.Win32Exception(result);
            }
            SetHandle(library);
        }
        catch
        {
            if (safeToFree) NativeLibrary.Free(library);
            closeRequested.TrySetResult(false);
            throw;
        }
    }

    public override bool IsInvalid => handle == nint.Zero;
    internal Exception? CloseFailure => closeFailure;

    internal nint OptionalExport455(string name)
    {
        ObjectDisposedException.ThrowIf(IsClosed || servicesClosed, this);

        return NativeLibrary.TryGetExport(handle, name, out nint pointer) ? pointer : nint.Zero;
    }

    internal nint ExportPointer(string name)
    {
        ObjectDisposedException.ThrowIf(IsClosed || servicesClosed, this);

        return NativeLibrary.GetExport(handle, name);
    }

    private static T Export<T>(nint library, string name) where T : Delegate
        => Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(library, name));

    private void Report(Exception error)
    {
        // A managed exception must never unwind through a native ABI callback.
        // Session owner records this fatal service fault and performs its real
        // process/image shutdown; it is never advertised as successful work.
        Interlocked.CompareExchange(ref closeFailure, error, null);
        try
        {
            fault(error);
        }
        catch (Exception reporting)
        {
            Interlocked.CompareExchange(ref reportingFailure, reporting, null);
        }
    }

    private int Reserve(ulong owner, nint output)
    {
        try
        {
            ulong id = threads.Reserve(image(owner));
            Marshal.WriteInt64(output, unchecked((long)id));

            return 0;
        }
        catch (OutOfMemoryException)
        {
            return ErlDriverThreadBridgeNames.NoMemory;
        }
        catch (Exception error)
        {
            Report(error);

            return ErlDriverThreadBridgeNames.InvalidArgument;
        }
    }

    private int Publish(ulong id, nint thread)
    {
        try
        {
            threads.Publish(id, thread);

            return 0;
        }
        catch (OutOfMemoryException)
        {
            return ErlDriverThreadBridgeNames.NoMemory;
        }
        catch (Exception error)
        {
            Report(error);

            return ErlDriverThreadBridgeNames.InvalidArgument;
        }
    }

    private void Abort(ulong id)
    {
        try
        {
            threads.AbortUncreated(id);
        }
        catch (Exception error)
        {
            Report(error);
        }
    }

    internal ulong ExchangeOwner(ulong owner)
    {
        ObjectDisposedException.ThrowIf(IsClosed || servicesClosed, this);

        return exchange(owner);
    }

    internal ulong ReadOwner()
    {
        ObjectDisposedException.ThrowIf(IsClosed || servicesClosed, this);
        ulong owner = exchange(0);
        try
        {
            return owner;
        }
        finally
        {
            exchange(owner);
        }
    }

    internal unsafe IReadOnlyDictionary<string, Delegate> ReadCallbacks(ErlDriverAbiLayout layout)
    {
        ObjectDisposedException.ThrowIf(IsClosed || servicesClosed, this);
        void* table = NativeMemory.AllocZeroed(checked((nuint)layout.CallbackBytes));
        if (table == null) throw new OutOfMemoryException();
        try
        {
            int result = callbacks((nint)table, checked((nuint)layout.CallbackBytes));
            if (result != 0) throw new System.ComponentModel.Win32Exception(result);
            var values = new Dictionary<string, Delegate>(StringComparer.Ordinal);
            foreach (var slot in ErlDriverCallbackSlots.Fields)
            {
                if (slot.Name != ErlDriverThreadBridgeNames.EqualThreads
                    && !ErlDriverThreadBridgeNames.CallbackPrefixes.Any(prefix => slot.Name.StartsWith(prefix, StringComparison.Ordinal))) continue;
                nint function = Marshal.ReadIntPtr((nint)table, layout.CallbackOffset(slot.Name));
                if (function == nint.Zero || slot.Signature is null) throw new InvalidDataException(ErlDriverAbiNames.IncompleteCallbacks);
                values.Add(slot.Name, Marshal.GetDelegateForFunctionPointer(function, slot.Signature));
            }
            if (values.Count != ErlDriverThreadBridgeNames.CallbackCount) throw new InvalidDataException(ErlDriverAbiNames.IncompleteCallbacks);

            return values;
        }
        finally
        {
            NativeMemory.Free(table);
        }
    }

    internal Task CloseServicesAsync()
    {
        closeRequested.TrySetResult(true);

        return closeTask;
    }

    private async Task CloseCore()
    {
        if (!await closeRequested.Task.ConfigureAwait(false)) return;
        await threads.CloseAsync().ConfigureAwait(false);
        // Caller has already joined image finish/entry work. Clear native FLS
        // destructor pointers even on CLR worker threads that outlive this DLL.
        int result = close();
        if (result != 0) throw new System.ComponentModel.Win32Exception(result);
        servicesClosed = true;
        if (closeFailure is { } error)
        {
            if (reportingFailure is { } reporting) throw new AggregateException(error, reporting);
            throw error;
        }
    }

    protected override bool ReleaseHandle()
    {
        if (!servicesClosed)
        {
            closeFailure ??= new InvalidOperationException(ErlDriverThreadBridgeNames.NotDrained);

            return false;
        }
        try
        {
            NativeLibrary.Free(handle);
            GC.KeepAlive(reserve);
            GC.KeepAlive(publish);
            GC.KeepAlive(abort);

            return true;
        }
        catch (Exception error)
        {
            closeFailure = error;

            return false;
        }
    }
}
