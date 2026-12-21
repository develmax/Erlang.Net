using System.Reflection;

namespace Erlang.Tests;

internal static class OriginalCountersRuntime
{
    internal static void RequireOutside(ProcessContext context)
    {
        const BindingFlags members = BindingFlags.Instance | BindingFlags.NonPublic;
        object runtimeGate = typeof(ProcessRuntime).GetField(OriginalCountersFields.RuntimeGateField, members)!.GetValue(context.Runtime)!;
        object mailboxGate = typeof(Mailbox).GetField(OriginalCountersFields.MailboxGateField, members)!.GetValue(context.Mailbox)!;
        OriginalCountersProtocol.Require(!Monitor.IsEntered(runtimeGate) && !Monitor.IsEntered(mailboxGate));
    }

    internal static object[] RequireNativeFive(ProcessRuntime runtime)
    {
        Type native = typeof(ProcessRuntime).Assembly.GetType(OriginalCountersFields.ErlangCountersNative421, true)!;
        MethodInfo capture = native.GetMethod(OriginalCountersFields.TryCapture, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!;

        return OriginalCountersNames.NativeFive.Select(signature =>
        {
            object?[] args = [runtime, OriginalCountersFields.ErtsInternal, signature.Item1, signature.Item2, null];
            OriginalCountersProtocol.Require((bool)capture.Invoke(null, args)! && args[4] is ErlangFunction);
            var body = (ErlangFunction)args[4]!;
            OriginalCountersProtocol.Require(body.Method.DeclaringType?.FullName?.StartsWith(native.FullName!, StringComparison.Ordinal) == true);

            return (object)new
            {
                Module = OriginalCountersFields.ErtsInternal,
                Function = signature.Item1,
                Arity = signature.Item2,
                DeclaringType = body.Method.DeclaringType!.FullName,
                Method = body.Method.Name,
                CaptureOnlyNotInvocationCounter = true
            };
        }).ToArray();
    }

    internal static ProcessRuntime Create(bool owned, RuntimeNativeMetadataImage metadata, OriginalCountersProfile profile)
    {
        var options = new ProcessRuntimeOptions { NativeMetadataImage = metadata };
        typeof(ProcessRuntimeOptions).GetProperty(OwnedGuestNames.PrivateOption, BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(options, owned);

        return new ProcessRuntime(
            OriginalAtomicsIdentityNames.LocalNode,
            null,
            OriginalCountersNames.MaximumProcesses,
            null,
            profile.Schedulers,
            options
        );
    }

    internal static async Task RequireProfile(ProcessContext context, OriginalCountersProfile expected)
    {
        async Task<Term> Info(string field) => await context.Runtime.Modules.Call(
            context,
            OriginalCountersFields.Erlang,
            OriginalCountersFields.SystemInfo,
            Term.A(field)
        );
        int wordSize = OriginalCountersProtocol.Int(await Info(OriginalCountersFields.Wordsize));
        int schedulers = OriginalCountersProtocol.Int(await Info(OriginalCountersFields.Schedulers));
        Term debug = await Info(OriginalCountersFields.DebugCompiled);
        OriginalCountersProtocol.Require(debug is Atom { Name: OriginalCountersFields.True or OriginalCountersFields.False });
        // This is the compiled runtime CounterRef layout, not test-assembly DEBUG
        // or provider metadata. Refuse before any memory leaf is compared.
        Type header = typeof(ProcessRuntime).Assembly.GetType(OriginalCountersFields.ErlangCountersMagicHeader421, true)!;
        bool hasDebugUlen = CountersPrefixChecks.PayloadType(header).GetField(OriginalCountersFields.CacheLineCount, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) is not null;
        OriginalCountersProtocol.Require(wordSize == expected.WordSize && schedulers == expected.Schedulers
            && (((Atom)debug).Name == OriginalCountersFields.True) == expected.DebugCompiled && hasDebugUlen == expected.DebugCompiled);
        int current = OriginalCountersProtocol.Int(await Info(OriginalCountersFields.SchedulersOnline));
        if (current != expected.Online)
            _ = await context.Runtime.Modules.Call(
                context,
                OriginalCountersFields.Erlang,
                OriginalCountersFields.SystemFlag,
                Term.A(OriginalCountersFields.SchedulersOnline),
                Term.I(expected.Online)
            );
        OriginalCountersProtocol.Require(OriginalCountersProtocol.Int(await Info(OriginalCountersFields.SchedulersOnline)) == expected.Online);
    }
}
