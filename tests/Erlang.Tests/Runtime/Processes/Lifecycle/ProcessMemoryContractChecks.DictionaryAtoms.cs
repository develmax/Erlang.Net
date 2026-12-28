using static Erlang.Term;
using static Erlang.Tests.ProcessMemoryContractNames;

namespace Erlang.Tests;

internal static partial class ProcessMemoryContractChecks
{
    internal static async Task DictionaryAtoms()
    {
        var selection = new RuntimeLibrarySelection([RuntimeModuleSelection.Managed(ErlangModuleNames.Module)]);
        await using var vm = await ProcessRuntime.CreateWithOptionsAsync(
            selection,
            new RuntimeLibraryStartupOptions { ManagedOnly = true },
            CancellationToken.None
        );
        await using var writer = new ProcessRuntime(1);
        await using var actor = new RuntimeNodeFoundationHostActor(vm);
        var target = await actor.Ready.WaitAsync(Deadline);
        var names = DictionaryOrderNames.ProbeAtoms;
        Atom[] atoms;
        int[] homes;
        using (vm.EnterAtomScope())
        {
            atoms = names.Select(A).ToArray();
            homes = names.Select(name => AtomNameRegistry.IndexOf(name) % DictionaryHomeSlots).ToArray();
        }

        // Give the caller a different registration history without changing
        // the receiver's table or assuming absolute ordinals in either VM.
        using (writer.EnterAtomScope())
        {
            foreach (var name in names.Reverse())
                AtomNameRegistry.Observe(name);
            var other = names.Select(name => AtomNameRegistry.IndexOf(name) % DictionaryHomeSlots);
            Require(!other.SequenceEqual(homes));
        }

        for (int index = 0; index < atoms.Length; index++)
        {
            for (int number = 0; number < DictionaryHomeSlots; number++)
            {
                await CheckOrder(
                    atoms[index],
                    homes[index],
                    number,
                    insertAtomFirst: true
                );
                await CheckOrder(
                    atoms[index],
                    homes[index],
                    number,
                    insertAtomFirst: false
                );
            }
        }
        vm.AssertManagedOnly();

        async Task CheckOrder(
            Atom atom,
            int home,
            int number,
            bool insertAtomFirst
        )
        {
            Term integer = I(number), value = I(1);
            Term first = insertAtomFirst ? atom : integer;
            Term second = insertAtomFirst ? integer : atom;
            using (writer.EnterAtomScope())
            {
                target.Dictionary[first] = value;
                target.Dictionary[second] = value;
                Require(target.Dictionary.Keys.SequenceEqual([first, second]));
            }

            // Distinct buckets are visited in descending order in the
            // result. A pair in the same bucket retains its insertion order.
            bool atomFirst = home > number || home == number && insertAtomFirst;
            Term high = atomFirst ? atom : integer;
            Term low = atomFirst ? integer : atom;
            var expected = List(Tuple(high, value), Tuple(low, value));
            var keys = List(high, low);
            await actor.InvokeAsync(async context =>
            {
                ValueTask<Term> Call(string function, params Term[] args) => vm.Modules.Call(
                    context,
                    ErlangModuleNames.Module,
                    function,
                    args
                );

                Require(AtomNameRegistry.IndexOf(atom.Name) % DictionaryHomeSlots == home);
                Require(A(DictionaryOrderNames.Collected).Equals(await Call(CallbackCollect)));
                Require(keys.Equals(await Call(ErlangBasicBifNames.GetKeys)));
                Require(keys.Equals(await Call(ErlangBasicBifNames.GetKeys, value)));
                Require(expected.Equals(await Call(ErlangModuleNames.Get)));
                var info = await Call(ProcessInfoNames.Function, context.Self, A(ProcessInfoNames.Dictionary));
                Require(Tuple(A(ProcessInfoNames.Dictionary), expected).Equals(info));
                Require(context.Dictionary.Keys.SequenceEqual([first, second]));
                Require(expected.Equals(await Call(ErlangModuleNames.Erase)));
                Require(await Call(ErlangModuleNames.Get) is Nil);

                return true;
            });
        }
    }
}
