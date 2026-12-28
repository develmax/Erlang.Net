using System.Reflection;
using static Erlang.Term;
using static Erlang.Tests.ProcessMemoryContractNames;

namespace Erlang.Tests;

internal static partial class ProcessMemoryContractChecks
{
    internal static async Task DictionaryUpdates()
    {
        var data = Read(DictionaryOrderNames.TransitionModule + Values);
        await VerifyDictionaryUpdates(data, guest: false);
        await VerifyDictionaryUpdates(data, guest: true);
    }

    private static async Task VerifyDictionaryUpdates(byte[] data, bool guest)
    {
        var modules = new List<RuntimeModuleSelection> { RuntimeModuleSelection.Managed(ErlangModuleNames.Module) };
        if (guest)
        {
            modules.Add(RuntimeModuleSelection.BeamWithRegistryImports(
                DictionaryOrderNames.TransitionModule,
                Read(DictionaryOrderNames.TransitionModule + Image),
                [ErlangModuleNames.Module]
            ));
        }

        await using var vm = await ProcessRuntime.CreateWithOptionsAsync(
            new RuntimeLibrarySelection(modules),
            new RuntimeLibraryStartupOptions { ManagedOnly = !guest },
            CancellationToken.None
        );
        var rows = Cons.Items(ExternalTermFormat.Decode(data)).Cast<TupleTerm>().ToArray();
        Require(rows.Length == DictionaryOrderNames.TransitionRows);
        var activation = typeof(ProcessContext).GetProperty(
            DictionaryOrderNames.GuestExecution,
            BindingFlags.NonPublic | BindingFlags.Instance
        )!;

        await using var actor = new RuntimeNodeFoundationHostActor(vm);
        await actor.InvokeAsync(async context =>
        {
            // The same process owns the host writes and crosses into BEAM
            // with three colliding entries still present on its first call.
            Require(activation.GetValue(context) is false);
            foreach (var row in rows)
            {
                foreach (TupleTerm pair in Cons.Items(row.Items[0]))
                {
                    var previous = await vm.Modules.Call(
                        context,
                        ErlangModuleNames.Module,
                        ErlangModuleNames.Put,
                        pair.Items[0],
                        pair.Items[1]
                    );
                    Require(previous.Equals(A(DictionaryOrderNames.Undefined)));
                }

                Term result = guest
                    ? await vm.Modules.Call(
                        context,
                        DictionaryOrderNames.TransitionModule,
                        DictionaryOrderNames.Replace,
                        row.Items[1],
                        row.Items[2]
                    )
                    : await ReplaceFromHost(context, row.Items[1], row.Items[2]);
                Require(result.Equals(row.Items[3]));
                Require(context.Dictionary.Count == 0);
            }
            Require(activation.GetValue(context) is bool active && active == guest);

            return true;
        });
        if (!guest)
            vm.AssertManagedOnly();
    }

    private static async Task<Term> ReplaceFromHost(ProcessContext context, Term key, Term replacement)
    {
        ValueTask<Term> Call(string function, params Term[] args) => context.Runtime.Modules.Call(
            context,
            ErlangModuleNames.Module,
            function,
            args
        );

        var before = await Call(ErlangModuleNames.Get);
        Require(A(DictionaryOrderNames.Collected).Equals(await Call(CallbackCollect)));
        var previous = await Call(ErlangModuleNames.Put, key, replacement);
        var after = await Call(ErlangModuleNames.Get);
        var keys = await Call(ErlangBasicBifNames.GetKeys);
        var matching = await Call(ErlangBasicBifNames.GetKeys, replacement);
        var info = await Call(ProcessInfoNames.Function, context.Self, A(ProcessInfoNames.Dictionary));
        var removed = await Call(ErlangModuleNames.Erase);

        var reused = A(DictionaryOrderNames.Reused);
        Require(A(DictionaryOrderNames.Undefined).Equals(await Call(ErlangModuleNames.Put, key, reused)));
        Require(reused.Equals(await Call(ErlangModuleNames.Erase, key)));
        Require(await Call(ErlangModuleNames.Get) is Nil);
        Require(A(DictionaryOrderNames.Collected).Equals(await Call(CallbackCollect)));

        return Tuple(
            before,
            previous,
            after,
            keys,
            matching,
            info,
            removed
        );
    }
}
