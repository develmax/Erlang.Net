// Derived from Erlang/OTP 29.2.1 lib/stdlib/src/rand.erl. Copyright Ericsson AB 2015-2026.
// SPDX-License-Identifier: Apache-2.0. See licenses/OTP-LICENSE.txt and the retained source.
using System.Collections.Concurrent;
using System.Numerics;
using N = Erlang.RandNames;

namespace Erlang;

internal sealed partial class RandModule(ProcessContext context)
{
    private const string Module = RandLibraryNames.Module;
    private static readonly ConcurrentDictionary<int, Term> Locations = new();

    internal static void Register(ModuleRegistry registry)
        => registry.InstallPreloaded(target =>
        {
            void Add(int arity, params string[] names)
            {
                foreach (var function in names)
                    target.RegisterReviewedManagedLibrary789(
                        Module,
                        function,
                        arity,
                        (caller, args) => new RandModule(caller).Invoke(function, args)
                    );
            }

            Add(
                0,
                N.ExportSeed,
                N.Uniform,
                N.Real,
                N.Jump,
                N.Normal,
                N.MwcSeed
            );
            Add(
                1,
                N.Seed,
                N.SeedS,
                N.ExportSeedS,
                N.Uniform,
                N.UniformS,
                N.RealS,
                N.Bytes,
                N.Jump,
                N.NormalS
            );
            Add(
                1,
                N.Shuffle,
                N.ExspNext,
                N.ExspJump,
                N.SplitMix,
                N.Mwc,
                N.MwcValue32,
                N.MwcValue,
                N.MwcFloat,
                N.MwcSeed
            );
            Add(
                1,
                N.Jump512,
                N.Jump20,
                N.ExroSeed,
                N.ExroNext,
                N.ExroState,
                N.FormatJump,
                N.FloatString,
                N.Bits64
            );
            Add(
                2,
                N.Seed,
                N.SeedS,
                N.UniformS,
                N.BytesS,
                N.Normal,
                N.ShuffleS,
                N.Seed58
            );
            Add(3, N.NormalS, N.MakeFloat);
        });

    private static Term Location(int line) => Locations.GetOrAdd(
        line,
        static number => Term.List(
            Term.Tuple(Term.A(ErlangSourceLocationNames.File), Term.String(N.Source)),
            Term.Tuple(Term.A(ErlangSourceLocationNames.Line), Term.I(number))
        )
    );

    private IDisposable Frame(string name, int arity, int line)
        => context.EnterGeneratedFunction(
            Module,
            name,
            arity,
            Location(line),
            new object()
        );

    private ErlangException Clause(string name, int line, params Term[] args)
        => RuntimeExceptionCapture.Call(
            context,
            new ErlangException(ErlangErrorReasons.FunctionClause),
            context.CaptureExecutionChain(),
            Module,
            name,
            args,
            false,
            Location(line)
        );

    private ErlangException Error(
        string name,
        int arity,
        int line,
        Term reason
    )
    {
        using var frame = Frame(name, arity, line);

        return context.CaptureSourceFailure(new ErlangException(reason));
    }

    private static ErlangException Match(Term value) => new(Term.Tuple(Term.A(ErlangErrorReasons.BadMatch), value));

    private static BigInteger IntegerValue(Term value) => value is Integer number ? number.Value
        : throw new ErlangException(ErlangErrorReasons.BadArithmetic);

    private static double Number(Term value) => value switch
    {
        Integer integer when integer.TryToDouble(out double number) => number,
        FloatTerm real => real.Value,
        _ => throw new ErlangException(ErlangErrorReasons.BadArithmetic)
    };

    private static double Number(BigInteger value) => Number(new Integer(value));

    private static TupleTerm Pair(Term value) => value is TupleTerm { Items.Count: 2 } pair ? pair : throw Match(value);

    private ValueTask<Term> Bif(string name, params Term[] args)
        => context.Runtime.Modules.Call(
            context,
            ErlangModuleNames.Module,
            name,
            args
        );

    private ValueTask<Term> Apply(Term function, params Term[] args)
    {
        if (function is not FunctionTerm code)
            throw new ErlangException(Term.Tuple(Term.A(ErlangErrorReasons.BadFunction), function));

        // A local call stays in this reviewed invocation. Only callbacks
        // registered by this module in this runtime have a HandlerRecipe.
        // Names, MFA, state map contents and user-supplied identities are
        // insufficient to establish that ownership.
        var owner = context.Runtime.Functions;
        if (code.Arity == args.Length && owner.TryCaptureStored(code, out var recipe)
            && recipe is HandlerRecipe local && ReferenceEquals(local.Owner, owner))
            return Callback(local.Identity.Name!.Name, args);

        return code.Invoke(context, args);
    }

    // Keep dictionary calls inside the actor only while executing a reviewed
    // guest invocation. The registry still selects the actual get/put bodies.
    private OwnedTermInvocation? Guest => context.CurrentOwned506 is
    { IsDisposed: false, CanBorrow507: true, BindingKind507: OwnedBindingKind.ReviewedManagedLibrary } active
        && active.OwnsContext507(context) && RuntimeActorExecutionTurn.IsOwnedBy(context) ? active : null;

    private async ValueTask<Term> ReadSeed()
    {
        if (Guest is not { } active) return await Bif(N.Get, Term.A(N.Key));
        var value = await context.Runtime.Modules.CallInto506(
            context,
            ErlangModuleNames.Module,
            N.Get,
            Term.A(N.Key)
        );

        // A user callback can erase the entry and collect before returning.
        return active.Frame.RetainLocalGraph507(value);
    }

    private async ValueTask<Term> Save(Term state)
    {
        if (Guest is { } active)
        {
            // Adopt fresh tuple/list scaffolding before the dictionary takes
            // custody. Existing function and state children keep their roots.
            var local = active.AdoptExpression507(state);
            _ = await context.Runtime.Modules.CallInto506(
                context,
                ErlangModuleNames.Module,
                N.Put,
                Term.A(N.Key),
                local
            );

            return local;
        }
        _ = await Bif(N.Put, Term.A(N.Key), state);

        return state;
    }

    private async ValueTask<Term> Current()
    {
        var state = await ReadSeed();

        return state is Atom { Name: N.Undefined } ? await Save(await Seed(Term.A(N.Exsss), null)) : state;
    }

    private static bool Export(Term state, out Term value)
    {
        if (state is TupleTerm { Items: [MapTerm handler, var raw] } && handler.TryGet(Term.A(N.Type), out var alg))
        {
            value = Term.Tuple(alg!, raw);

            return true;
        }
        value = Term.A(N.Undefined);

        return false;
    }

    private async ValueTask<Term> Invoke(string name, IReadOnlyList<Term> args)
    {
        using var caller = context.EnterSourceTailCall(Module, name);
        Term first = args.Count > 0 ? args[0] : Nil.Value;
        Term? second = args.Count > 1 ? args[1] : null;
        switch (name)
        {
            case N.Seed:
                using (Frame(name, args.Count, second == null ? 959 : 1055))
                    return await Save(await Seed(first, second));
            case N.SeedS:
                return await Seed(first, second);
            case N.ExportSeed:
                _ = Export(await ReadSeed(), out var current);

                return current;
            case N.ExportSeedS:
                return Export(first, out var value) ? value : throw Clause(name, 917, first);
            case N.UniformS:
                return await Uniform(second == null ? null : first, second ?? first);
            case N.RealS:
                return await Real(first);
            case N.BytesS:
                return await Bytes(first, second!);
            case N.Jump:
                if (args.Count == 1) return await Jump(first);
                using (Frame(name, 0, 1744))
                    return await Save(await Jump(await Current()));
            case N.NormalS:
                if (args.Count == 1) return await Normal(first);
                if (second is Integer x && x.Value.Sign < 0 || second is FloatTerm y && y.Value < 0)
                    throw Clause(
                        name,
                        1878,
                        first,
                        second!,
                        args[2]
                    );
                var sample = Pair(await Normal(args[2]));

                return Term.Tuple(await Scale(first, second!, sample.Items[0]), sample.Items[1]);
            case N.ShuffleS:
                return await Shuffle(first, second!);
            case N.Uniform or N.Normal or N.Bytes or N.Real or N.Shuffle:
                return await Implicit(name, args);
            case N.ExspNext:
                return PairStep(N.ExspNext, first);
            case N.ExspJump:
                return await PairJump(first, false);
            case N.SplitMix:
                var next = Split(IntegerValue(first));

                return Term.Tuple(new Integer(next.Value), new Integer(next.State));
            case N.MwcSeed when args.Count == 0:
                var seed = await DefaultSeed();

                return new Integer((Hash(seed.A) ^ Hash(seed.B) ^ Hash(seed.C)) + 1);
            case N.Mwc or N.MwcValue32 or N.MwcValue or N.MwcFloat or N.MwcSeed:
                return Mwc(name, first);
            case N.Jump20 or N.Jump512:
                return await RingJump(first, name);
            case N.ExroSeed:
                return SeedRaw(N.Exro, first);
            case N.ExroNext or N.ExroState:
                return await RingStep(name, first);
            case N.FormatJump:
                return await FormatJump(first);
            case N.Seed58:
                return await SeedWords(first, second!);
            case N.MakeFloat:
                return MakeFloat(first, second!, args[2]);
            case N.FloatString:
                return await FloatString(first);
            case N.Bits64:
                return await BitCount(first);
            default:
                throw new ErlangException(ErlangErrorReasons.UndefinedFunction);
        }
    }

    private async ValueTask<Term> Implicit(string name, IReadOnlyList<Term> args)
    {
        if (name == N.Normal && args.Count == 2)
        {
            var factor = await MathCall(N.Sqrt, args[1]);
            var sample = await Implicit(N.Normal, []);

            return new FloatTerm(Number(args[0]) + factor * Number(sample));
        }

        int line = name switch
        {
            N.Normal => 1768,
            N.Shuffle => 1905,
            N.Real => 1286,
            N.Bytes => 1553,
            _ => args.Count == 0 ? 1115 : 1143
        };
        using var frame = Frame(name, args.Count, line);
        var state = await Current();
        Term result = name switch
        {
            N.Normal => await Normal(state),
            N.Shuffle => await Shuffle(args[0], state),
            N.Real => await Real(state),
            N.Bytes => await Bytes(args[0], state),
            _ => await Uniform(args.Count == 0 ? null : args[0], state)
        };
        var pair = Pair(result);
        _ = await Save(pair.Items[1]);

        return pair.Items[0];
    }
}
