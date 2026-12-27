using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using static Erlang.Tests.RandContractNames;

namespace Erlang.Tests;

internal sealed partial class RandContract
{
    private Term state = Nil.Value;
    private readonly List<Term> messages = [];

    internal static void Require(bool value, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!value) throw new InvalidDataException($"{Failure} at line {line}");
    }

    internal static IEnumerable<RuntimeModuleSelection> Selection(Func<string, byte[]>? image)
    {
        yield return RuntimeModuleSelection.Managed(Runtime);
        yield return RuntimeModuleSelection.Managed(Lists);
        yield return RuntimeModuleSelection.Managed(MathApi);
        if (image == null)
        {
            yield return RuntimeModuleSelection.Managed(Module, [Runtime, Lists, MathApi]);
            yield break;
        }
        foreach (var support in IoSupport(image)) yield return support;
        yield return RuntimeModuleSelection.Beam(Module, image(Module), [Runtime, Lists, MathApi, Io, Library, Re]);
    }

    internal static IEnumerable<RuntimeModuleSelection> IoSupport(Func<string, byte[]> image)
    {
        yield return RuntimeModuleSelection.Managed(Binary);
        yield return RuntimeModuleSelection.Managed(Maps);
        yield return RuntimeModuleSelection.Managed(UnicodeUtil);
        yield return RuntimeModuleSelection.Managed(Unicode, [Lists, UnicodeUtil]);
        yield return RuntimeModuleSelection.Managed(StringApi, [Lists, Unicode, UnicodeUtil]);
        yield return RuntimeModuleSelection.Managed(Re, [Runtime, Unicode]);
        yield return RuntimeModuleSelection.Managed(Network);
        yield return RuntimeModuleSelection.BeamWithRegistryImports(Io, image(Io), [Runtime, Library, Network, Unicode]);
        yield return RuntimeModuleSelection.BeamWithRegistryImports(Library, image(Library),
            [Runtime, Io, Formatter, Lists, Maps, StringApi, Unicode]);
        yield return RuntimeModuleSelection.BeamWithRegistryImports(Formatter, image(Formatter),
            [Binary, Runtime, Library, Lists, StringApi, Unicode]);
    }

    internal static async Task Exercise(ProcessRuntime vm, Func<ProcessContext, Task> body)
    {
        Exception? failure = null;
        var actor = vm.Spawn(async caller =>
        {
            try
            {
                await body(caller);
            }
            catch (Exception error)
            {
                failure = error;
            }

            return Nil.Value;
        });
        var reason = await actor.Completion.WaitAsync(TimeSpan.FromSeconds(DeadlineSeconds));
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
        Require(reason is Atom { Name: Normal });
    }

    internal static async Task<byte[]> Replay(byte[] fixture, Func<string, byte[]>? image, RandContractPart? part = null)
    {
        Require(Convert.ToHexString(SHA256.HashData(fixture)) == FixtureHash);
        var data = (TupleTerm)ExternalTermFormat.Decode(fixture);
        var signatures = Cons.Items(data.Items[0]).Cast<TupleTerm>()
            .Select(row => (((Atom)row.Items[0]).Name, (int)((Integer)row.Items[1]).Value)).ToHashSet();
        var vmOptions = new RuntimeLibraryStartupOptions { ManagedOnly = image == null };
        await using var vm = await ProcessRuntime.CreateWithOptionsAsync(new RuntimeLibrarySelection(Selection(image)), vmOptions, default);
        var choice = vm.LibrarySelection.Modules.Single(item => item.Module == Module);
        Require(signatures.Count == ExportCount && choice.RegistryImports.Count == 0);
        Require(signatures.SetEquals(choice.Exports.Where(entry => entry.Name != Metadata).Select(entry => (entry.Name, entry.Arity))));
        if (image == null)
        {
            vm.AssertManagedOnly();
            Require(vm.LibrarySelection.Modules.All(item => item.Backend == RuntimeModuleBackend.Managed
                && item.RegistryImports.Count == 0 && item.InputSha256 == null));
            await Exercise(vm, CheckHandlerOwnership);
        }
        else
        {
            foreach (var (name, digest) in Images)
                Require(vm.LibrarySelection.Modules.Single(item => item.Module == name) is
                { Backend: RuntimeModuleBackend.Beam, InputSha256: var hash } && hash == digest);
        }
        var entries = Cons.Items(data.Items[1]).Cast<TupleTerm>().ToArray();
        RandContractPart.Validate(entries);
        var selected = entries.Where(entry => part == null || part.Includes(entry.Items[0])).ToArray();
        var groups = new List<Term>();
        var failures = new List<string>();
        int cases = 0, exceptions = 0;
        foreach (TupleTerm entry in selected)
        {
            var model = new RandContract();
            await Exercise(
                vm,
                async caller =>
            {
                var rows = new List<Term>();
                foreach (TupleTerm row in Cons.Items(entry.Items[1]))
                {
                    var operation = (TupleTerm)row.Items[0];
                    Term actual = await model.Observe(caller, operation);
                    if (actual is TupleTerm { Items: [Atom { Name: ExceptionTag }, _, _] }) ++exceptions;
                    ++cases;
                    if (!row.Items[1].Equals(actual))
                        failures.Add($"{cases} {entry.Items[0]} {operation} expected {row.Items[1]}, got {actual}");
                    rows.Add(Term.Tuple(operation, actual));
                }
                groups.Add(Term.Tuple(entry.Items[0], Cons.From(rows)));
            }
            );
        }
        if (failures.Count > 0)
            throw new InvalidDataException($"{Failure} {failures.Count} of {cases}{Environment.NewLine}{string.Join(Environment.NewLine, failures)}");
        Require(cases == (part?.Cases ?? Cases) && exceptions == (part?.Errors ?? Exceptions) && groups.Count == (part?.Groups ?? Groups));
        byte[] result = ExternalTermFormat.Encode(Term.Tuple(data.Items[0], Cons.From(groups)));
        var expected = part == null ? fixture : ExternalTermFormat.Encode(Term.Tuple(data.Items[0], Cons.From(selected)));
        Require(result.AsSpan().SequenceEqual(expected));
        if (image == null) vm.AssertManagedOnly();

        return result;
    }

    private static Term Project(MapTerm handler, Term raw)
    {
        bool plugin = handler.Get(Term.A(RandContractNames.Type)) is Atom { Name: Plugin };
        var fields = new Dictionary<Term, Term>();
        foreach (var (key, item) in handler.Entries)
        {
            if (item is not FunctionTerm function) fields[key] = item;
            else if (plugin) fields[key] = Term.Tuple(Term.A(Callback), Term.I(function.Arity));
            else
            {
                var identity = function.LocalIdentity ?? throw new InvalidDataException(Failure);
                fields[key] = Term.Tuple(
                    identity.Module,
                    identity.Name!,
                    Term.I(function.Arity),
                    Term.A(Local),
                    Term.I(identity.OldIndex),
                    Cons.From(function.Environment)
                );
            }
        }

        return Term.Tuple(new MapTerm(fields), raw);
    }

    private async ValueTask<Term> Observe(ProcessContext context, TupleTerm operation)
    {
        string name = ((Atom)operation.Items[0]).Name;
        var arguments = new List<Term>();
        foreach (Term value in Cons.Items(operation.Items[1]))
            arguments.Add(value switch
            {
                Atom { Name: State } => state,
                Atom { Name: Raw } => ((TupleTerm)state).Items[1],
                Atom { Name: Export } => await context.Runtime.Modules.Call(
                    context,
                    Module,
                    ExportSeedS,
                    state
                ),
                TupleTerm { Items: [Atom { Name: Plugin }, Atom kind, var raw] } => Term.Tuple(Handler(kind.Name), raw),
                _ => value
            });

        async ValueTask<Term> Invoke()
        {
            Term result;
            try
            {
                result = await context.Runtime.Modules.Call(
                    context,
                    Module,
                    name,
                    arguments.ToArray()
                );
            }
            catch (ErlangException error)
            {
                return Term.Tuple(Term.A(ExceptionTag), Term.A(error.ExceptionClass), error.Reason);
            }
            if (name == MwcSeed && arguments.Count == 0)
            {
                Require(result is Integer s && s.Value >= 1 && s.Value <= (1L << 58));

                return Term.A("true");
            }
            if (name is Seed or SeedS or Jump && result is TupleTerm { Items: [MapTerm h, var raw] })
            {
                if (name == SeedS && arguments is [Atom])
                {
                    var saved = await context.Runtime.Modules.Call(
                        context,
                        Module,
                        ExportSeedS,
                        result
                    );
                    Require((await context.Runtime.Modules.Call(
                        context,
                        Module,
                        SeedS,
                        saved
                    )).Equals(result));

                    return Project(
                        h,
                        Term.A(raw switch
                        {
                            Integer => IntegerShape,
                            Cons { Head: Integer, Tail: Integer } => PairShape,
                            TupleTerm { Items: [var list, Nil] } when Cons.Items(list).Count() == 16 => RingShape,
                            _ => throw new InvalidDataException(Failure)
                        })
                    );
                }
                state = result;

                return Project(h, raw);
            }
            if (name is UniformS or RealS or NormalS or ShuffleS or BytesS
                && result is TupleTerm { Items: [var sample, TupleTerm { Items: [MapTerm returned, var updated] } next] })
            {
                Require(((TupleTerm)arguments[^1]).Items[0].Equals(returned));
                state = next;

                return Term.Tuple(sample, updated);
            }

            return result;
        }

        if (name != FormatJump) return await Invoke();
        var vm = context.Runtime;
        Pid old = vm.GetGroupLeader(context);
        messages.Clear();
        var device = vm.Spawn(async owner =>
        {
            while (true)
            {
                var item = await owner.ReceiveAsync(value => value);
                if (item is Atom { Name: Finish }) return Nil.Value;
                if (item is not TupleTerm { Items: [Atom { Name: Request }, Pid from, var key, var request] })
                    throw new InvalidDataException(Failure);
                messages.Add(ExternalTermFormat.Decode(ExternalTermFormat.Encode(request)));
                vm.Send(from, Term.Tuple(Term.A(Reply), key, Term.A(Ok)));
            }
        });
        Require(vm.SetGroupLeader(device.Pid, context.Self));
        Term output;
        try
        {
            output = await Invoke();
        }
        finally
        {
            Require(vm.SetGroupLeader(old, context.Self));
            vm.Send(device.Pid, Term.A(Finish));
        }
        Require(await device.Completion is Atom { Name: Normal });

        return Term.Tuple(output, Cons.From(messages));
    }
}
