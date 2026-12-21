using Erlang.Differential;

namespace Erlang.Tests;

internal static class AtomVmChecks
{
    internal static async Task Isolation()
    {
        await using var first = new ProcessRuntime();
        await using var second = new ProcessRuntime();
        string name = AtomVmNames.Prefix + Guid.NewGuid().ToString();
        int hostCount = AtomNameRegistry.Count;
        int otherCount = second.AtomCount;
        using (first.EnterAtomScope())
        {
            int before = AtomNameRegistry.Count;
            Term.A(name);
            await Task.Yield();
            Check(AtomNameRegistry.Exists(name) && first.AtomCount == before + 1);
            using (second.EnterAtomScope())
            {
                Check(!AtomNameRegistry.Exists(name));
                await Task.Yield();
                Check(!AtomNameRegistry.Exists(name));
            }
            Check(AtomNameRegistry.Exists(name));
        }
        Check(!AtomNameRegistry.Exists(name) && AtomNameRegistry.Count == hostCount);
        Check(second.AtomCount == otherCount);
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        ProcessHandle actor = first.Spawn(async _ =>
        {
            await Task.Yield();
            Check(AtomNameRegistry.Exists(name));
            completion.SetResult();

            return Term.A(AtomVmNames.Ok);
        });
        await completion.Task.WaitAsync(TimeSpan.FromSeconds(AtomVmNames.TimeoutSeconds));
        await actor.Completion;
    }

    internal static async Task Import()
    {
        await using var first = new ProcessRuntime();
        await using var second = new ProcessRuntime();
        Term imported;
        using (first.EnterAtomScope())
            imported = Term.Tuple(Term.A(AtomVmNames.Imported));
        using (second.EnterAtomScope())
            Check(!AtomNameRegistry.Exists(AtomVmNames.Imported));
        second.Modules.Register(
            AtomVmNames.Erlang,
            AtomVmNames.Identity,
            1,
            (_, arguments) => ValueTask.FromResult(arguments[0])
        );
        await Execute(second, context => second.Modules.Call(
            context,
            AtomVmNames.Erlang,
            AtomVmNames.Identity,
            imported
        ));
        using (second.EnterAtomScope())
            Check(AtomNameRegistry.Exists(AtomVmNames.Imported));
    }

    internal static async Task BinaryIdentity()
    {
        await using var first = new ProcessRuntime();
        await using var second = new ProcessRuntime();
        Term atom = Term.A(AtomVmNames.Imported);
        Term one = await Execute(first, context => first.Modules.Call(
            context,
            AtomVmNames.Erlang,
            AtomVmNames.AtomToBinary,
            atom
        ));
        Term repeat = await Execute(first, context => first.Modules.Call(
            context,
            AtomVmNames.Erlang,
            AtomVmNames.AtomToBinary,
            atom
        ));
        Term other = await Execute(second, context => second.Modules.Call(
            context,
            AtomVmNames.Erlang,
            AtomVmNames.AtomToBinary,
            atom
        ));
        Check(ReferenceEquals(one, repeat) && !ReferenceEquals(one, other) && one.Equals(other));
    }

    internal static async Task SafeDecode()
    {
        await using var first = new ProcessRuntime();
        await using var second = new ProcessRuntime();
        string name = AtomVmNames.Prefix + Guid.NewGuid();
        byte[] data = ExternalTermFormat.Encode(Term.A(name));
        bool rejected = false;
        try
        {
            first.ImportExternalTerm(data, new EtfDecodeOptions { Safe = true });
        }
        catch (ErlangException error) when (error.Reason.Equals(Term.A(ErlangErrorReasons.BadArgument)))
        {
            rejected = true;
        }
        Check(rejected);
        first.ImportExternalTerm(data);
        Check(first.ImportExternalTerm(data, new EtfDecodeOptions { Safe = true }).Term.Equals(Term.A(name)));
        using (second.EnterAtomScope())
            Check(!AtomNameRegistry.Exists(name));
    }

    internal static Task Exhaustion() => Exhaustion(AtomVmNames.ListToAtom, false);

    internal static Task BinaryExhaustion() => Exhaustion(AtomVmNames.BinaryToAtom, false);

    internal static Task EncodedExhaustion() => Exhaustion(AtomVmNames.BinaryToAtom, true);

    private static async Task Exhaustion(string function, bool encoded)
    {
        await using var first = new ProcessRuntime(
            ProcessNodeDefaults.Local,
            null,
            AtomVmNames.Processes,
            null,
            2,
            new ProcessRuntimeOptions { MaximumAtoms = AtomVmNames.Capacity }
        );
        await using var survivor = new ProcessRuntime();
        bool caught = false;
        bool unwound = false;
        int guestCatch = 0;
        int guestAfter = 0;
        using var module = GeneratedModuleCompiler.Compile(AtomVmNames.Source, AtomVmNames.SourceName);
        module.Definition.Register(first.Modules);
        first.Modules.Register(
            AtomVmNames.Erlang,
            AtomVmNames.CatchMarker,
            0,
            (_, _) =>
        {
            guestCatch++;

            return ValueTask.FromResult<Term>(Term.A(AtomVmNames.Ok));
        }
        );
        first.Modules.Register(
            AtomVmNames.Erlang,
            AtomVmNames.AfterMarker,
            0,
            (_, _) =>
        {
            guestAfter++;

            return ValueTask.FromResult<Term>(Term.A(AtomVmNames.Ok));
        }
        );
        int before = first.AtomCount;
        string text = AtomVmNames.Last;
        Term argument = function == AtomVmNames.ListToAtom ? Term.String(text) : new BitString(System.Text.Encoding.UTF8.GetBytes(text));
        Term[] arguments = encoded ? [argument, Term.A(AtomVmNames.Utf8)] : [argument];
        Term[] warmArguments = arguments.ToArray();
        warmArguments[0] = function == AtomVmNames.ListToAtom
            ? Term.String(AtomVmNames.Warm)
            : new BitString(System.Text.Encoding.UTF8.GetBytes(AtomVmNames.Warm));
        await Execute(
            first,
            context => first.Modules.Call(
                context,
                AtomVmNames.Module,
                AtomVmNames.Run,
                Term.A(function),
                Cons.From(warmArguments)
            )
        );
        Check(guestCatch == 0 && guestAfter == 1);
        guestAfter = 0;
        first.Spawn(context =>
        {
            try
            {
                for (int index = 0; first.AtomCount < first.AtomLimit; index++)
                    Term.A(AtomVmNames.ExhaustedPrefix + index);
                first.Modules.Call(
                    context,
                    AtomVmNames.Module,
                    AtomVmNames.Run,
                    Term.A(function),
                    Cons.From(arguments)
                ).GetAwaiter().GetResult();
            }
            catch (ErlangException)
            {
                caught = true;
            }
            finally
            {
                unwound = true;
            }

            return ValueTask.FromResult<Term>(Term.A(AtomVmNames.Ok));
        });
        RuntimeHaltResult result = await first.HaltCompletion.WaitAsync(TimeSpan.FromSeconds(AtomVmNames.TimeoutSeconds));
        await first.HaltQuiescence.WaitAsync(TimeSpan.FromSeconds(AtomVmNames.TimeoutSeconds));
        Check(before < first.AtomLimit && first.AtomCount == first.AtomLimit);
        Check(result.Status == 1 && !caught && unwound && survivor.Lifecycle == RuntimeLifecycleState.Running);
        Check(guestCatch == 0 && guestAfter == 0);
        Term live = await Execute(survivor, _ => ValueTask.FromResult<Term>(Term.A(AtomVmNames.Ok)));
        Check(live.Equals(Term.A(AtomVmNames.Ok)));
    }

    private static async Task<Term> Execute(ProcessRuntime runtime, Func<ProcessContext, ValueTask<Term>> action)
    {
        var result = new TaskCompletionSource<Term>(TaskCreationOptions.RunContinuationsAsynchronously);
        ProcessHandle actor = runtime.Spawn(async context =>
        {
            try
            {
                result.SetResult(await action(context));
            }
            catch (Exception error)
            {
                result.SetException(error);
                throw;
            }

            return Term.A(AtomVmNames.Ok);
        });
        Term value = await result.Task.WaitAsync(TimeSpan.FromSeconds(AtomVmNames.TimeoutSeconds));
        await actor.Completion;

        return value;
    }

    private static void Check(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException(AtomVmNames.Failure);
    }
}
