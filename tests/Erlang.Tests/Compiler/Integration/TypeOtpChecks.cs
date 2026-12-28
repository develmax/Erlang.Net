using M = Erlang.DirectOtpModuleNames;
using static Erlang.Tests.TypeOtpTestNames;
using static Erlang.Term;
using static Erlang.ErlangBooleanAtoms;

namespace Erlang.Tests;

internal static partial class TypeOtpChecks
{
    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Owners, VerifyOwners);
        test(TypeOtpTestNames.Boolean, () => Run(VerifyBoolean));
        test(IntegerRange, () => Run(VerifyIntegers));
        test(Singleton, () => Run(VerifySingleton));
        test(LargeMap, () => Run(VerifyLargeMap));
        test(TupleLimit, () => Run(VerifyTuple));
        test(FunctionValue, () => Run(VerifyFunction));
        test(BitUnit, () => Run(VerifyUnits));
        test(BinaryRange, () => Run(VerifyRange));
        test(OlderTypes, () => Run(VerifyVersions));
        test(Truncated, () => Run(VerifyBroken));
        test(DepthLimit, () => Run(VerifyDepth));
        test(FoldLocation, () => Run(VerifyFold));
        test(TupleError, () => Run(VerifyBadTuple));
        test(Fields, () => Run(VerifyFields));
    }

    private static void Require(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException(Failure);
    }

    private static Task<ProcessRuntime> Create()
    {
        var names = M.Required(M.Name_beam_types);
        var options = names.Select(name => RuntimeModuleSelection.Managed(name)).ToList();
        options.Add(RuntimeModuleSelection.Managed(M.Name_beam_types, names));

        return ProcessRuntime.CreateWithOptionsAsync(
            new RuntimeLibrarySelection(options),
            new RuntimeLibraryStartupOptions { ManagedOnly = true },
            CancellationToken.None
        );
    }

    private static async Task Run(Func<ProcessContext, Task> test)
    {
        await using var runtime = await Create();
        await using var caller = new RuntimeNodeFoundationHostActor(runtime);
        await caller.InvokeAsync(async context =>
        {
            await test(context);

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static ValueTask<Term> Call(ProcessContext context, string operation, params Term[] arguments)
        => context.Runtime.Modules.Call(
            context,
            M.Name_beam_types,
            operation,
            arguments
        );

    private static async Task<Term[]> FailureTrace(ValueTask<Term> call, Term reason)
    {
        try
        {
            await call;
            throw new InvalidOperationException(Failure);
        }
        catch (ErlangException error)
        {
            Require(error.ExceptionClass == ErlangExceptionClasses.Error && error.Reason.Equals(reason));
            Require(error.StackTraceTerm is Cons);

            return Cons.Items(error.StackTraceTerm).ToArray();
        }
    }

    private static Term Frame(
        string owner,
        string function,
        Term arity,
        int line
    ) => Tuple(
        A(owner),
        A(function),
        arity,
        List(Tuple(A(ErlangSourceLocationNames.File), String(owner + Extension)), Tuple(A(ErlangSourceLocationNames.Line), I(line)))
    );

    private static async Task VerifyOwners()
    {
        await using var runtime = await Create();
        var rows = runtime.LibrarySelection.Modules;
        var names = M.Required(M.Name_beam_types).ToHashSet(StringComparer.Ordinal);
        Require(names.Count == Dependencies);
        names.Add(M.Name_beam_types);
        Require(names.SetEquals(rows.Select(row => row.Module)));
        Require(rows.All(row => row.Backend == RuntimeModuleBackend.Managed && row.ManagedAssemblies.Count > 0));
        Require(rows.Single(row => row.Module == M.Name_beam_types).Exports.Count == PublicEntries);
        Require(!runtime.Modules.IsModuleLoaded(M.Name_graph));
        runtime.AssertManagedOnly();
    }

    private static async Task VerifyBoolean(ProcessContext context)
    {
        Term yes = await Call(context, MakeAtom, A(True));
        Term no = await Call(context, MakeAtom, A(False));
        Term both = await Call(context, MakeBoolean);
        Require(both.Equals(Tuple(A(AtomType), List(A(False), A(True)))));
        Require((await Call(context, IsBoolean, both)).Equals(A(True)));
        Require((await Call(
            context,
            Join,
            no,
            yes
        )).Equals(both));
        Require((await Call(
            context,
            Subtract,
            both,
            yes
        )).Equals(no));
        Require((await Call(
            context,
            Meet,
            no,
            yes
        )).Equals(A(None)));
    }

    private static Term Range(Term minimum, Term maximum)
        => Tuple(A(IntegerType), Tuple(minimum, maximum));

    private static async Task VerifyIntegers(ProcessContext context)
    {
        var wide = System.Numerics.BigInteger.One << LargeBits;
        Term low = new Integer(-wide);
        Term high = new Integer(wide);
        Term result = await Call(
            context,
            MakeInteger,
            low,
            high
        );
        Require(result.Equals(Range(low, high)));
        Require((await Call(context, MakeInteger, high)).Equals(Range(high, high)));
        var clause = A(ErlangErrorReasons.FunctionClause);
        await FailureTrace(Call(
            context,
            MakeInteger,
            high,
            low
        ), clause);
        await FailureTrace(Call(context, MakeInteger, new FloatTerm(0.0)), clause);
    }

    private static async Task VerifySingleton(ProcessContext context)
    {
        Term value = Tuple(A(True), I(-1), Nil.Value);
        Term inferred = await Call(context, MakeType, value);
        Require((await Call(context, GetValue, inferred)).Equals(Tuple(A(Ok), value)));
        var empty = new MapTerm([]);
        Term type = await Call(context, MakeType, empty);
        Require(type.Equals(Tuple(A(MapType), A(None), A(None))));
        Require((await Call(context, GetValue, type)).Equals(Tuple(A(Ok), empty)));
    }

    private static async Task VerifyFunction(ProcessContext context)
    {
        var identity = new ExternalFunctionIdentity(A(Maps), A(Put), FunctionArity);
        var function = context.Runtime.Functions.External(context.Runtime, identity);
        var inferred = await Call(context, MakeType, function);
        Require(inferred.Equals(Tuple(
            A(FunType),
            I(FunctionArity),
            A(Any),
            A(Any)
        )));

        // A host-only delegate lacks the external/local identity fun_info requires.
        var opaque = new FunctionTerm(FunctionArity, (_, _) => throw new InvalidOperationException(Failure));
        await FailureTrace(Call(context, MakeType, opaque), A(ErlangErrorReasons.BadArgument));
    }
}
