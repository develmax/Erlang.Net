namespace Erlang.Tests;

internal static class RegexNativeChecks
{
    internal static async Task NativeAndErrors()
    {
        await using var runtime = new ProcessRuntime();
        var engine = await RuntimeNativePrimitiveProviders.RegisterRegexAsync411(runtime, runtime.Modules, RegexNativeAccess.Admission());
        try
        {
            RegexNativeAccess.Require(runtime.NativePrimitives.Bindings.Count(b => b.Module == RegexNativeNames.Module) == 5);
            await using var actor = new RuntimeNodeFoundationHostActor(runtime);
            await actor.InvokeAsync(async context =>
            {
                var pattern = RegexNativeAccess.Pattern(await RegexNativeAccess.Call(
                    context,
                    RegexNativeNames.Compile,
                    RegexNativeNames.Bytes(RegexNativeNames.PrefixPattern),
                    Term.List(Term.A(RegexNativeNames.Unicode))
                ));
                RegexNativeAccess.Require((await RegexNativeAccess.Call(
                    context,
                    RegexNativeNames.Run,
                    RegexNativeNames.Bytes(RegexNativeNames.PrefixSubject),
                    pattern
                )).Equals(RegexNativeAccess.Match(0, 3)));
                RegexNativeAccess.Require((await RegexNativeAccess.Call(
                    context,
                    RegexNativeNames.Run,
                    RegexNativeNames.Bytes(RegexNativeNames.NonMatchSubject),
                    pattern,
                    Nil.Value
                )).Equals(Term.A(RegexNativeNames.NoMatch)));
                var syntax = await RegexNativeAccess.Call(context, RegexNativeNames.Compile, RegexNativeNames.Bytes(RegexNativeNames.InvalidPattern));
                RegexNativeAccess.Require(syntax is TupleTerm result && result.Items[0].Equals(Term.A(RegexNativeNames.ErrorAtom)));
                var version = await RegexNativeAccess.Call(context, RegexNativeNames.Version);
                RegexNativeAccess.Require(version.Equals(RegexNativeNames.Bytes(RegexNativeNames.ExpectedVersion)));
                try
                {
                    await RegexNativeAccess.Call(
                        context,
                        RegexNativeNames.Compile,
                        Term.A(RegexNativeNames.InvalidAtom),
                        Nil.Value
                    );
                    throw new InvalidOperationException(RegexNativeNames.Failed);
                }
                catch (ErlangException error)
                {
                    RegexNativeAccess.Require(error.Reason.Equals(Term.A(ErlangErrorReasons.BadArgument)));
                    var frame = (TupleTerm)Cons.Items(error.StackTraceTerm).First();
                    RegexNativeAccess.Require(frame.Items.Count == 4 && frame.Items[0].Equals(Term.A(RegexNativeNames.Module)) && frame.Items[1].Equals(Term.A(RegexNativeNames.Compile))
                        && frame.Items[2].Equals(Term.List(Term.A(RegexNativeNames.InvalidAtom), Nil.Value)));
                }

                return true;
            });
        }
        finally
        {
            await runtime.DisposeAsync();
        }
        RegexNativeAccess.Empty(engine);
    }

    internal static async Task OwnershipAndRollback()
    {
        await using var runtime = new ProcessRuntime();
        var engine = await RuntimeNativePrimitiveProviders.RegisterRegexAsync411(runtime, runtime.Modules, RegexNativeAccess.Admission());
        try
        {
            await using var actor = new RuntimeNodeFoundationHostActor(runtime);
            Term? retained = null;
            await actor.InvokeAsync(async context =>
            {
                retained = RegexNativeAccess.Pattern(await RegexNativeAccess.Call(
                    context,
                    RegexNativeNames.Compile,
                    RegexNativeNames.Bytes(RegexNativeNames.SingleValue),
                    Nil.Value
                ));
                var tuple = (TupleTerm)retained;
                Term forged = Term.Tuple(
                    tuple.Items[0],
                    Term.I(100),
                    tuple.Items[2],
                    tuple.Items[3],
                    tuple.Items[4]
                );
                try
                {
                    await RegexNativeAccess.Call(
                        context,
                        RegexNativeNames.Run,
                        RegexNativeNames.Bytes(RegexNativeNames.SingleValue),
                        forged
                    );
                    throw new InvalidOperationException(RegexNativeNames.Failed);
                }
                catch (NotSupportedException) { }

                return true;
            });
            await using var foreign = new ProcessRuntime();
            await using var other = new RuntimeNodeFoundationHostActor(foreign);
            await other.InvokeAsync(async context =>
            {
                try
                {
                    await engine.RunAsync(
                        context,
                        RegexNativeNames.Bytes(RegexNativeNames.SingleValue),
                        retained!,
                        Nil.Value
                    );
                    throw new InvalidOperationException(RegexNativeNames.Failed);
                }
                catch (ArgumentException) { }

                return true;
            });
            await runtime.DisposeAsync();
            RegexNativeAccess.Empty(engine);
            GC.KeepAlive(retained); // External guest resource remains alive but cannot keep native code/DLL live after settled close.
        }
        finally
        {
            await runtime.DisposeAsync();
        }
        await using var nested = new ProcessRuntime();
        bool nestedRefused = false;
        try
        {
            await nested.InitializeModulesAsync(registry => RuntimeNativePrimitiveProviders.RegisterRegexAsync411(nested, registry, RegexNativeAccess.Admission()).AsTask().GetAwaiter().GetResult());
        }
        catch (InvalidOperationException)
        {
            nestedRefused = true;
        }
        RegexNativeAccess.Require(nestedRefused && !nested.Modules.IsModuleLoaded(RegexNativeNames.Module));
        await using var displaced = new ProcessRuntime();
        displaced.Modules.Register(
            RegexNativeNames.Module,
            RegexNativeNames.Version,
            0,
            (_, _) => ValueTask.FromResult<Term>(Nil.Value)
        );
        bool refused = false;
        try
        {
            await RuntimeNativePrimitiveProviders.RegisterRegexAsync411(displaced, displaced.Modules, RegexNativeAccess.Admission());
        }
        catch (InvalidOperationException)
        {
            refused = true;
        }
        RegexNativeAccess.Require(refused && !System.Diagnostics.Process.GetCurrentProcess().Modules.Cast<System.Diagnostics.ProcessModule>().Any(module => Path.GetFileName(module.FileName).Equals(RegexNativeNames.BeamImage, StringComparison.OrdinalIgnoreCase)));
        RegexNativeAccess.Require(displaced.NativePrimitives.Bindings.All(binding => binding.Module != RegexNativeNames.Module));
    }
}
