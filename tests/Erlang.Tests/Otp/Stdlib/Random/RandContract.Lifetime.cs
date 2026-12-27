using System.Security.Cryptography;
using static Erlang.Tests.RandContractNames;

namespace Erlang.Tests;

internal sealed partial class RandContract
{
    internal const string LifetimeFixture = "rand_lifetime.etf";
    private const string LifetimeHash = "AB489D484D5E6607B98581FDA8DD85E5A8E80C5EEC32CB6F753B25D0D153BFF8";
    private const int Episodes = 10;
    private const string Collect = "garbage_collect";
    private const string True = "true";
    private const string Undefined = "undefined";
    private const string Get = "get";
    private const string Erase = "erase";
    private const string Send = "send";
    private const string Ready = "ready";
    private const string Down = "DOWN";
    private const string Encode = "term_to_binary";
    private const string Decode = "binary_to_term";
    private const string Info = "fun_info";
    private const string Mfa = "fun_info_mfa";
    private const string ReplaceAlgorithm = "exsp";
    private const int Range = 1000000;

    internal static async Task<byte[]> Lifetime(byte[] fixture, Func<string, byte[]>? image)
    {
        Require(Convert.ToHexString(SHA256.HashData(fixture)) == LifetimeHash);
        var options = new RuntimeLibraryStartupOptions { ManagedOnly = image == null };
        await using var vm = await ProcessRuntime.CreateWithOptionsAsync(new RuntimeLibrarySelection(Selection(image)), options, default);
        if (image == null) vm.AssertManagedOnly();
        else Require(vm.LibrarySelection.Modules.Single(item => item.Module == Module).InputSha256 == Images[Module]);
        var rows = new List<Term>();
        var saved = new List<byte[]>();
        await Exercise(
            vm,
            async caller =>
        {
            foreach (TupleTerm row in Cons.Items(ExternalTermFormat.Decode(fixture)))
            {
                var result = await Transfer(caller, row.Items[0], saved);
                if (!result.Equals(row.Items[1])) throw new InvalidDataException($"{Failure} {row.Items[0]} {result}");
                rows.Add(Term.Tuple(row.Items[0], result));
            }
        }
        );
        var bytes = ExternalTermFormat.Encode(Cons.From(rows));
        Require(rows.Count == Episodes && fixture.AsSpan().SequenceEqual(bytes));
        if (image == null) vm.AssertManagedOnly();
        await ColdStart(saved, fixture, image);

        return bytes;
    }

    private static async Task ColdStart(IReadOnlyList<byte[]> saved, byte[] fixture, Func<string, byte[]>? image)
    {
        // No seed/seed_s call in this runtime may publish a local function as
        // a side effect before decoding the transferred state.
        var options = new RuntimeLibraryStartupOptions { ManagedOnly = image == null };
        await using var vm = await ProcessRuntime.CreateWithOptionsAsync(new RuntimeLibrarySelection(Selection(image)), options, default);
        if (image == null) vm.AssertManagedOnly();
        await Exercise(
            vm,
            async caller =>
        {
            int index = 0;
            foreach (TupleTerm row in Cons.Items(ExternalTermFormat.Decode(fixture)))
            {
                var expected = (TupleTerm)row.Items[1];
                var encoded = new BitString(saved[index++]);
                var state = (TupleTerm)await vm.Modules.Call(
                    caller,
                    Runtime,
                    Decode,
                    encoded
                );
                var next = (FunctionTerm)((MapTerm)state.Items[0]).Get(Term.A(Next));
                var step = await next.Invoke(caller, [state.Items[1]]);
                Require(expected.Items[1].Equals(step));
                Require(expected.Items[0].Equals(await vm.Modules.Call(
                    caller,
                    Runtime,
                    Mfa,
                    next
                )));
                var pair = (TupleTerm)await vm.Modules.Call(
                    caller,
                    Module,
                    UniformS,
                    Term.I(Range),
                    state
                );
                Require(expected.Items[2].Equals(pair.Items[0]));
                Require(expected.Items[3].Equals(await vm.Modules.Call(
                    caller,
                    Module,
                    ExportSeedS,
                    pair.Items[1]
                )));
            }
            Require(index == Episodes);
        }
        );
        if (image == null) vm.AssertManagedOnly();
    }

    private static async Task<Term> Transfer(ProcessContext caller, Term algorithm, List<byte[]> saved)
    {
        var vm = caller.Runtime;

        ValueTask<Term> Bif(string name, params Term[] args) => vm.Modules.Call(
            caller,
            Runtime,
            name,
            args
        );

        ValueTask<Term> Call(string name, params Term[] args) => vm.Modules.Call(
            caller,
            Module,
            name,
            args
        );

        _ = await Bif(Erase, Term.A(Key));
        var parent = caller.Self;
        var (owner, monitor) = vm.SpawnMonitor(
            caller,
            async child =>
        {
            Require(await vm.Modules.Call(child, Module, ExportSeed) is Atom { Name: Undefined });
            var initial = await vm.Modules.Call(
                child,
                Module,
                Seed,
                algorithm,
                SeedTuple()
            );
            Require(await vm.Modules.Call(child, Runtime, Collect) is Atom { Name: True });
            var current = await vm.Modules.Call(
                child,
                Runtime,
                Get,
                Term.A(Key)
            );
            Require(current.Equals(initial));
            var encoded = await vm.Modules.Call(
                child,
                Runtime,
                Encode,
                current
            );
            _ = await vm.Modules.Call(
                child,
                Runtime,
                Send,
                parent,
                Term.Tuple(Term.A(Ready), current, encoded)
            );

            return Nil.Value;
        }
        );
        var reason = await caller.ReceiveAsync(value => value is TupleTerm
        { Items: [Atom { Name: Down }, var key, _, Pid child, var exit] }
                && monitor.Equals(key) && owner.Pid.Equals(child) ? exit : null);
        Require(reason is Atom { Name: Normal });
        var message = (TupleTerm)(await caller.ReceiveAsync(value =>
            value is TupleTerm { Items: [Atom { Name: Ready }, _, _] } ? value : null))!;
        Require(await Call(ExportSeed) is Atom { Name: Undefined });
        var original = (TupleTerm)message.Items[1];
        saved.Add(((BitString)message.Items[2]).ToArray());
        var restored = (TupleTerm)await Bif(Decode, message.Items[2]);
        Require(original.Equals(restored));
        Require(original.Equals(await Call(SeedS, algorithm, SeedTuple())));
        var next = (FunctionTerm)((MapTerm)restored.Items[0]).Get(Term.A(Next));
        var info = await Bif(Mfa, next);
        Require((await Bif(Info, next, Term.A(RandContractNames.Type))).Equals(Term.Tuple(Term.A(RandContractNames.Type), Term.A(Local))));
        var step = await next.Invoke(caller, [restored.Items[1]]);
        var result = (TupleTerm)await Call(UniformS, Term.I(Range), original);
        var sample = result.Items[0];
        var updated = result.Items[1];
        var exported = await Call(ExportSeedS, updated);
        Require(original.Equals(await Call(Seed, original)));
        Require(sample.Equals(await Call(Uniform, Term.I(Range))));
        Require(exported.Equals(await Call(ExportSeed)));
        _ = await Call(Seed, Term.A(ReplaceAlgorithm), Term.I(-1));
        Require(updated.Equals(await Call(Seed, await Bif(Decode, await Bif(Encode, exported)))));
        Require(await Bif(Collect) is Atom { Name: True });
        var final = await Call(Uniform);
        Require(final.Equals(((TupleTerm)await Call(UniformS, updated)).Items[0]));

        return Term.Tuple(
            info,
            step,
            sample,
            exported,
            final,
            await Call(ExportSeed)
        );
    }

    private static Term SeedTuple() => Term.Tuple(Term.I(13), Term.I(17), Term.I(19));
}
