using System.Reflection;
using System.Runtime.InteropServices;
using static Erlang.Tests.NativeResourceLifetimeAccess;

namespace Erlang.Tests;

internal static class NativeResourceThreadAccess
{
    internal const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    internal const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int NativeThreadType();

    internal static int ThreadType()
    {
        Type callbacks = typeof(ProcessRuntime).Assembly.GetType(NativeResourceTestNames.CallbackType, true)!;
        nint pointer = callbacks.GetMethod(NativeResourceTestNames.Read, Static)!.MethodHandle.GetFunctionPointer();

        return Marshal.GetDelegateForFunctionPointer<NativeThreadType>(pointer)();
    }

    internal static int AuxiliaryLane()
        => (int)typeof(ProcessRuntime).Assembly.GetType(NativeResourceTestNames.AuxiliaryScope, true)!
            .GetProperty(NativeResourceTestNames.Lane, Static)!.GetValue(null)!;

    internal static bool ActualSelectedAuxiliary(ProcessRuntime runtime, int lane)
    {
        object dispatcher = typeof(ProcessRuntime).GetField(NativeResourceTestNames.Dispatcher, Instance)!.GetValue(runtime)!;
        Array lanes = (Array)dispatcher.GetType().GetField(NativeResourceTestNames.Lanes, Instance)!.GetValue(dispatcher)!;
        object selected = lanes.GetValue(lane - 1)!;

        return (bool)Property(selected, NativeResourceTestNames.AuxiliaryRunning)
            && PropertyOrNull(selected, NativeResourceTestNames.Running) is null;
    }

    private static object? PropertyOrNull(object value, string name)
        => value.GetType().GetProperty(name, Instance)!.GetValue(value);

    internal static int BrokerThread(ProcessRuntime runtime)
    {
        object domain = Property(runtime, NativeResourceLifetimeNames.Domain);
        var worker = (Thread)domain.GetType().GetField(NativeResourceTestNames.Worker, Instance)!.GetValue(domain)!;

        return worker.ManagedThreadId;
    }

    internal static void ReleaseViaGuestGc(ProcessContext context, object payload, BitString binary)
    {
        object heap = Property(context, NativeResourceTestNames.Heap);
        using var frame = (IDisposable)Call(heap, NativeResourceTestNames.Enter)!;
        int slot = (int)Call(frame, NativeResourceTestNames.Reserve)!;
        Call(
            frame,
            NativeResourceTestNames.Set,
            slot,
            binary
        );
        Call(payload, NativeResourceTestNames.ReleaseNative);
        Call(frame, NativeResourceTestNames.Clear, slot);
        Call(heap, NativeResourceTestNames.Collect);
    }
}
