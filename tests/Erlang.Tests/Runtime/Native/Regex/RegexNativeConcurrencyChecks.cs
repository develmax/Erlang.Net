namespace Erlang.Tests;

internal static class RegexNativeConcurrencyChecks
{
    internal static async Task LargeUnicodeResume()
    {
        await using var runtime = new ProcessRuntime();
        var engine = await RuntimeNativePrimitiveProviders.RegisterRegexAsync411(runtime, runtime.Modules, RegexNativeAccess.Admission());
        try
        {
            await using var actor = new RuntimeNodeFoundationHostActor(runtime);
            await actor.InvokeAsync(async context =>
            {
                var pattern = RegexNativeAccess.Pattern(await RegexNativeAccess.Call(
                    context,
                    RegexNativeNames.Compile,
                    RegexNativeNames.Bytes(RegexNativeNames.UnicodeAllPattern),
                    Term.List(Term.A(RegexNativeNames.Unicode))
                ));
                var bytes = RegexNativeNames.Bytes(new string('a', 1000000));
                var result = await RegexNativeAccess.Call(
                    context,
                    RegexNativeNames.Run,
                    bytes,
                    pattern
                );
                RegexNativeAccess.Require(result.Equals(RegexNativeAccess.Match(0, 1000000)) && engine.Report.Yields > 0);

                return true;
            });
        }
        finally
        {
            await runtime.DisposeAsync();
        }
        RegexNativeAccess.Empty(engine);
    }

    internal static async Task ConcurrentRunsAndHeldCapability()
    {
        await using var runtime = new ProcessRuntime();
        var engine = await RuntimeNativePrimitiveProviders.RegisterRegexAsync411(runtime, runtime.Modules, RegexNativeAccess.Admission());
        try
        {
            await using var first = new RuntimeNodeFoundationHostActor(runtime);
            await using var second = new RuntimeNodeFoundationHostActor(runtime);
            Term pattern = await first.InvokeAsync(async context => RegexNativeAccess.Pattern(await RegexNativeAccess.Call(context, RegexNativeNames.Compile, RegexNativeNames.Bytes(RegexNativeNames.SingleValue))));
            var results = await Task.WhenAll(
                first.InvokeAsync(async context => await RegexNativeAccess.Call(
                    context,
                    RegexNativeNames.Run,
                    RegexNativeNames.Bytes(RegexNativeNames.OffsetSubject),
                    pattern
                )),
                second.InvokeAsync(async context => await RegexNativeAccess.Call(
                    context,
                    RegexNativeNames.Run,
                    RegexNativeNames.Bytes(RegexNativeNames.RepeatedSubject),
                    pattern
                ))
            );
            RegexNativeAccess.Require(results[0].Equals(RegexNativeAccess.Match(1, 1)) && results[1].Equals(RegexNativeAccess.Match(0, 1)));
            await first.InvokeAsync(async context =>
            {
                try
                {
                    await RegexNativeAccess.Call(
                        context,
                        RegexNativeNames.Compile,
                        RegexNativeNames.Bytes(RegexNativeNames.SingleValue),
                        Term.List(Term.A(RegexNativeNames.Caseless))
                    );
                    throw new InvalidOperationException(RegexNativeNames.Failed);
                }
                catch (NotSupportedException) { }

                return true;
            });
            RegexNativeAccess.Require(engine.Report.MatchDataCreated == 2 && engine.Report.MatchDataFreed == 2);
        }
        finally
        {
            await runtime.DisposeAsync();
        }
        RegexNativeAccess.Empty(engine);
    }
}
