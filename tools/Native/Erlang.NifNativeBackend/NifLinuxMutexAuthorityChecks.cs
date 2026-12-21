using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
namespace Erlang.NifNativeBackend;

internal static unsafe class NifLinuxMutexAuthorityChecks
{
    private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic;

    internal static object Namespace(ProcessRuntime runtime) => typeof(ProcessRuntime).GetField(NifLinuxMutexNames.Namespace, Fields)!.GetValue(runtime)!;

    internal static nint Library(ProcessRuntime runtime) => (nint)Namespace(runtime).GetType().GetField(NifLinuxMutexNames.Library, Fields)!.GetValue(Namespace(runtime))!;

    private static NifNativeAllocationOwner Owner(ProcessRuntime runtime) => (NifNativeAllocationOwner)typeof(NifNativeLibraryOwner)
        .GetField(NifLinuxMutexNames.Allocations, Fields)!.GetValue(NifMutexLifecycleChecks.CaptureOwner(runtime.Modules.CurrentCodeImage(NifLinuxMutexNames.Module)!))!;

    internal static string Witness(ProcessRuntime runtime) => (string)Namespace(runtime).GetType()
        .GetProperty(NifLinuxMutexNames.PthreadWitness, Fields)!.GetValue(Namespace(runtime))!;

    internal static string CheckedWitness(ProcessRuntime runtime, ulong minimumCreates)
    {
        string value = Witness(runtime);
        using var document = JsonDocument.Parse(value);
        foreach (var binding in document.RootElement.GetProperty(NifLinuxMutexNames.Bindings).EnumerateArray())
        {
            using var rows = JsonDocument.Parse(binding.GetString()!);
            foreach (var row in rows.RootElement.EnumerateArray())
                Require(row.GetProperty(NifLinuxMutexNames.LookupMatches).GetBoolean());
        }
        using var calls = JsonDocument.Parse(document.RootElement.GetProperty(NifLinuxMutexNames.Calls).GetString()!);
        var values = calls.RootElement.EnumerateArray().ToDictionary(
            row => row.GetProperty(NifLinuxMutexNames.Name).GetString()!,
            row => row.GetProperty(NifLinuxMutexNames.Calls).GetUInt64()
        );
        Require(values[NifNativeLinuxPthreadControlNames.Symbols[0]] >= minimumCreates
            && values[NifNativeLinuxPthreadControlNames.Symbols[1]] >= minimumCreates);

        return value;
    }

    internal static void Check(ProcessRuntime a, ProcessRuntime b)
    {
        nint ca = NifNativeLinuxNamespaceApi.Symbol(Library(a), NifLinuxMutexNames.Create);
        nint da = NifNativeLinuxNamespaceApi.Symbol(Library(a), NifLinuxMutexNames.Destroy);
        nint ta = NifNativeLinuxNamespaceApi.Symbol(Library(a), NifLinuxMutexNames.TryLock);
        nint ua = NifNativeLinuxNamespaceApi.Symbol(Library(a), NifLinuxMutexNames.Unlock);
        nint cb = NifNativeLinuxNamespaceApi.Symbol(Library(b), NifLinuxMutexNames.Create);
        nint db = NifNativeLinuxNamespaceApi.Symbol(Library(b), NifLinuxMutexNames.Destroy);
        int baseline = NifNativeAllocationOwner.LiveMutexCount795;
        nint left = 0, right = 0;
        byte[] text = Encoding.UTF8.GetBytes(NifLinuxMutexNames.ControlName + '\0');
        try
        {
            // Genuine extension calls with NO ambient NIF scope: namespace
            // capability, not thread-local context, supplies exact VM authority.
            fixed (byte* name = text)
            {
                left = ((delegate* unmanaged[Cdecl]<byte*, nint>)ca)(name);
                right = ((delegate* unmanaged[Cdecl]<byte*, nint>)cb)(name);
            }
            Require(left != 0 && right != 0);
            Require(ReferenceEquals(NifNativeAllocationOwner.ResolveMutex795(left).Owner.Arena528, a.NativeAllocationDomain)
                && ReferenceEquals(NifNativeAllocationOwner.ResolveMutex795(right).Owner.Arena528, b.NativeAllocationDomain));
            var beforeA = a.NativeAllocationSnapshot;
            var beforeB = b.NativeAllocationSnapshot;
            var wrongCreate = new NifNativeFailureState();
            using (var scope = new NifNativeCallbackScope(Owner(b), wrongCreate))
            {
                fixed (byte* name = text) Require(((delegate* unmanaged[Cdecl]<byte*, nint>)ca)(name) == 0);
                ExpectRejected(wrongCreate);
            }
            var wrongOperation = new NifNativeFailureState();
            using (var scope = new NifNativeCallbackScope(Owner(b), wrongOperation))
            {
                Require(((delegate* unmanaged[Cdecl]<nint, int>)ta)(left) == NifNativeMutexNames.Invalid);
                ExpectRejected(wrongOperation);
            }
            var foreignHandle = new NifNativeFailureState();
            using (var scope = new NifNativeCallbackScope(Owner(a), foreignHandle))
            {
                Require(((delegate* unmanaged[Cdecl]<nint, int>)ta)(right) == NifNativeMutexNames.Invalid);
                ExpectRejected(foreignHandle);
            }
            Require(a.NativeAllocationSnapshot == beforeA && b.NativeAllocationSnapshot == beforeB);
            var positive = new NifNativeFailureState();
            nint stale;
            using (var scope = new NifNativeCallbackScope(Owner(a), positive))
            {
                Require(((delegate* unmanaged[Cdecl]<nint, int>)ta)(left) == 0);
                ((delegate* unmanaged[Cdecl]<nint, void>)ua)(left);
                ((delegate* unmanaged[Cdecl]<nint, void>)da)(left);
                positive.ThrowPending();
                stale = left;
                left = 0;
            }
            var destroyed = new NifNativeFailureState();
            using (var scope = new NifNativeCallbackScope(Owner(a), destroyed))
            {
                Require(((delegate* unmanaged[Cdecl]<nint, int>)ta)(stale) == NifNativeMutexNames.Invalid);
                ExpectRejected(destroyed);
            }
            Require(NifNativeAllocationOwner.LiveMutexCount795 == baseline + 1);
        }
        finally
        {
            if (left != 0) ((delegate* unmanaged[Cdecl]<nint, void>)da)(left);
            if (right != 0) ((delegate* unmanaged[Cdecl]<nint, void>)db)(right);
        }
        Require(NifNativeAllocationOwner.LiveMutexCount795 == baseline);
    }

    private static void ExpectRejected(NifNativeFailureState failure)
    {
        try
        {
            failure.ThrowPending();
        }
        catch (InvalidOperationException error) when (error.Message == NifNativeMutexNames.InvalidHandle)
        {
            return;
        }
        throw new InvalidOperationException(NifLinuxMutexNames.Failure);
    }

    private static void Require(bool value)
    {
        if (!value) throw new InvalidOperationException(NifLinuxMutexNames.Failure);
    }
}
