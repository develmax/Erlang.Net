using System.Reflection;
using System.Runtime.ExceptionServices;
using Erlang;

namespace Erlang.Tests;

internal static class NativeDistributionAccess
{
    private static readonly Assembly Assembly = typeof(ProcessRuntime).Assembly;
    private static readonly Type WakeType = Assembly.GetType(NativeDistributionNames.WakeType)!;
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    internal static object NewWake() => Activator.CreateInstance(WakeType, nonPublic: true)!;

    internal static Task Capture(object wake)
        => (Task)WakeType.GetMethod(NativeDistributionNames.Capture, Instance)!.Invoke(wake, null)!;

    internal static void Wake(object wake)
        => WakeType.GetMethod(NativeDistributionNames.Wake, Instance)!.Invoke(wake, null);

    internal static byte[] Copy(
        string kind,
        byte[] header,
        byte[] body,
        byte[][]? segments = null
    )
    {
        object value = Enum.Parse(Assembly.GetType(NativeDistributionNames.KindType)!, kind);
        object output = Activator.CreateInstance(
            Assembly.GetType(NativeDistributionNames.OutputType)!,
            Instance,
            null,
            [value, header, body, segments, true],
            null
        )!;
        try
        {
            return (byte[])Assembly.GetType(NativeDistributionNames.InputType)!
                .GetMethod(NativeDistributionNames.Copy, BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [output])!;
        }
        catch (TargetInvocationException failure) when (failure.InnerException is { } cause)
        {
            ExceptionDispatchInfo.Capture(cause).Throw();
            throw;
        }
    }
}
