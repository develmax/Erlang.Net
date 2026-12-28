using static Erlang.Term;
using static Erlang.Tests.ProcessMemoryContractNames;

namespace Erlang.Tests;

internal static partial class ProcessMemoryContractChecks
{
    internal static async Task HostDictionaryOrder()
    {
        var calls = Cons.Items(ExternalTermFormat.Decode(Read(DictionaryCalls + Values))).Cast<TupleTerm>().ToArray();
        var results = Cons.Items(ExternalTermFormat.Decode(Read(DictionaryExpected + Values))).ToArray();
        Require(calls.Length == DictionaryCallCount && calls.Length == results.Length);

        var selection = new RuntimeLibrarySelection([RuntimeModuleSelection.Managed(ProcessMemoryContractNames.Runtime)]);
        await using var vm = await ProcessRuntime.CreateWithOptionsAsync(
            selection,
            new RuntimeLibraryStartupOptions { ManagedOnly = true },
            CancellationToken.None
        );
        await using var actor = new RuntimeNodeFoundationHostActor(vm);
        await actor.InvokeAsync(async context =>
        {
            ValueTask<Term> Call(string function, params Term[] args) => vm.Modules.Call(
                context,
                ProcessMemoryContractNames.Runtime,
                function,
                args
            );

            int snapshots = 0;
            var self = await Call(ErlangModuleNames.Self);
            for (int i = 0; i < calls.Length; i++)
            {
                var name = ((Atom)calls[i].Items[0]).Name;
                var input = Cons.Items(calls[i].Items[1]).ToArray();
                Term actual = await Call(name, input);
                Require(results[i].Equals(actual));
                if (name != ErlangModuleNames.Get || input.Length != 0)
                    continue;
                var info = await Call(ProcessInfoNames.Function, self, A(ProcessInfoNames.Dictionary));
                Require(Tuple(A(ProcessInfoNames.Dictionary), actual).Equals(info));
                snapshots++;
            }
            Require(snapshots == DictionaryInfoCount && context.Dictionary.Count == 0);

            // Host clients retain their public enumeration order even when
            // the Erlang BIF exposes the opposite order for these two keys.
            Term first = I(DictionaryHomeSlots), second = I(1);
            context.Dictionary[first] = first;
            context.Dictionary[second] = second;
            Require(List(second, first).Equals(await Call(ErlangBasicBifNames.GetKeys)));
            Require(context.Dictionary.Keys.SequenceEqual([first, second]));
            Require(context.Dictionary.Values.SequenceEqual([first, second]));
            Require(context.Dictionary.Select(pair => pair.Key).SequenceEqual([first, second]));
            context.Dictionary.Clear();

            return true;
        });
        vm.AssertManagedOnly();
    }
}
