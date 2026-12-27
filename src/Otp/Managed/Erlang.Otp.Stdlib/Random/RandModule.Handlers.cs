// Derived from Erlang/OTP 29.2.1 lib/stdlib/src/rand.erl. Copyright Ericsson AB 2015-2026.
// SPDX-License-Identifier: Apache-2.0. See licenses/OTP-LICENSE.txt and the retained source.
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using N = Erlang.RandNames;

namespace Erlang;

internal sealed partial class RandModule
{
    private sealed record HandlerRecipe(RuntimeFunctionEntries Owner, LocalFunctionIdentity Identity, int Arity)
        : IRuntimeStoredFunctionRecipe
    {
        public FunctionTerm Rebind(IReadOnlyList<Term> environment)
        {
            var callback = new FunctionTerm(
                Identity,
                Arity,
                environment,
                (execution, args)
                => new RandModule((ProcessContext)execution).Callback(Identity.Name!.Name, args)
            );
            Owner.RegisterStoredSource(callback, this);

            return callback;
        }
    }

    private static readonly ConditionalWeakTable<ProcessRuntime, IReadOnlyDictionary<string, MapTerm>> Handlers = new();

    internal static void RegisterHandlers(ProcessRuntime runtime) => _ = Handlers.GetValue(runtime, BuildHandlers);

    private MapTerm Handler(string algorithm) => Handlers.GetValue(context.Runtime, BuildHandlers)[algorithm];

    private static IReadOnlyDictionary<string, MapTerm> BuildHandlers(ProcessRuntime runtime)
    {
        string[] algorithms = [N.Exsss, N.Exs64, N.ExsPlus, N.Exsp, N.Exs1024, N.Exs1024s, N.Exrop, N.Exro, N.Dummy];

        return algorithms.ToDictionary(algorithm => algorithm, algorithm => BuildHandler(runtime, algorithm));
    }

    private static MapTerm BuildHandler(ProcessRuntime runtime, string algorithm)
    {
        var owner = runtime.Functions;
        var fingerprint = (BitString)runtime.Modules.ModuleInformation(Module, ModuleInformationKeys.Md5);
        int legacy = (int)(BinaryPrimitives.ReadUInt32BigEndian(fingerprint.ToArray())
            >> (FunctionCodeLayout.UniquePrefixBits - FunctionCodeLayout.OldUniqueBits));
        var fields = new Dictionary<Term, Term> { [Term.A(N.Type)] = Term.A(algorithm) };

        // FunT indices are the indices of the named local callbacks in the
        // pinned release. The unique code identity belongs to this runtime.
        void Add(
            string key,
            string name,
            int index,
            int arity = 1
        )
        {
            var identity = new LocalFunctionIdentity(
                Term.A(Module),
                Term.A(name),
                index,
                legacy,
                fingerprint
            );
            var recipe = new HandlerRecipe(owner, identity, arity);
            owner.Register(
                identity,
                arity,
                0,
                recipe.Rebind
            );
            fields[Term.A(key)] = recipe.Rebind([]);
        }

        void UniformPair(string name, int index)
        {
            Add(N.Uniform, name, index);
            Add(
                N.UniformN,
                name,
                index + 1,
                2
            );
        }
        bool full = algorithm is N.Exs64 or N.Exs1024 or N.Exs1024s;
        int bits = full ? FullWidth : Width;
        if (algorithm is N.Exs64 or N.ExsPlus or N.Exs1024)
            fields[Term.A(N.Max)] = new Integer(Mask(bits));
        else
            fields[Term.A(N.Bits)] = Term.I(bits);
        if (algorithm is N.Exsp or N.Exrop or N.Exs1024s)
            fields[Term.A(N.Weak)] = Term.I(algorithm == N.Exs1024s ? 3 : 1);
        switch (algorithm)
        {
            case N.Exsss:
                Add(N.Next, N.ExsssNext, 0);
                UniformPair(N.ExsssUniform, 1);
                Add(N.Jump, N.ExsPlusJump, 3);
                break;
            case N.Exsp or N.ExsPlus:
                Add(N.Next, N.ExspNext, 5);
                if (algorithm == N.Exsp) UniformPair(N.ExspUniform, 7);
                Add(N.Jump, N.ExsPlusJump, 3);
                break;
            case N.Exs64:
                Add(N.Next, N.Exs64Next, 9);
                break;
            case N.Exs1024 or N.Exs1024s:
                Add(N.Next, N.Exs1024Next, 11);
                Add(N.Jump, N.Exs1024Jump, 12);
                break;
            case N.Exrop:
                Add(N.Next, N.ExropNext, 14);
                UniformPair(N.ExropUniform, 15);
                Add(N.Jump, N.ExropJump, 17);
                break;
            case N.Exro:
                Add(N.Next, N.ExroStarNext, 19);
                UniformPair(N.ExroUniform, 20);
                Add(N.Jump, N.ExroJump, 22);
                break;
            case N.Dummy:
                Add(N.Next, N.DummyNext, 24);
                UniformPair(N.DummyUniform, 25);
                break;
        }

        return new MapTerm(fields);
    }

    private async ValueTask<Term> Callback(string name, IReadOnlyList<Term> args)
    {
        var first = args[0];
        switch (name)
        {
            case N.ExsssNext or N.ExspNext or N.ExropNext:
                return PairStep(name, first);
            case N.Exs1024Next or N.ExroStarNext:
                return await RingStep(name, first);
            case N.Exs64Next:
                var result = Xor64(IntegerValue(first));

                return Term.Tuple(new Integer(result.Value), new Integer(result.State));
            case N.DummyNext:
                return Term.Tuple(first, new Integer(IntegerValue(first) ^ WordMask));
        }
        if (args[^1] is not TupleTerm { Items: [var handler, var raw] })
            throw Clause(name, CallbackLine(name, args.Count), args.ToArray());
        switch (name)
        {
            case N.ExsPlusJump or N.ExropJump:
                return Term.Tuple(handler, await PairJump(raw, name == N.ExropJump));
            case N.Exs1024Jump or N.ExroJump:
                return Term.Tuple(handler, await RingJump(raw, name == N.ExroJump ? N.Jump512 : N.Exs1024Jump));
            case N.DummyUniform:
                return Term.Tuple(args.Count == 1 ? new FloatTerm(0.5) : Term.I(1),
                    Term.Tuple(handler, new Integer(IntegerValue(raw) ^ WordMask)));
            case N.ExspUniform or N.ExsssUniform or N.ExropUniform or N.ExroUniform:
                var step = name switch
                {
                    N.ExspUniform => N.ExspNext,
                    N.ExsssUniform => N.ExsssNext,
                    N.ExroUniform => N.ExroStarNext,
                    _ => N.ExropNext
                };

                return await Draw(
                    handler,
                    raw,
                    args.Count == 1 ? null : first,
                    step
                );
            default:
                throw new ErlangException(ErlangErrorReasons.UndefinedFunction);
        }
    }

    private static int CallbackLine(string name, int arity) => name switch
    {
        N.ExsPlusJump => 2434,
        N.ExropJump => 2910,
        N.Exs1024Jump => 2578,
        N.ExroJump => 2756,
        N.ExspUniform => arity == 1 ? 2375 : 2385,
        N.ExsssUniform => arity == 1 ? 2381 : 2390,
        N.ExropUniform => arity == 1 ? 2893 : 2899,
        N.ExroUniform => arity == 1 ? 2744 : 2748,
        _ => arity == 1 ? 2944 : 2940
    };

    private ValueTask<Term> Jump(Term state)
    {
        if (state is not TupleTerm { Items: [MapTerm handler, _] }) throw Clause(N.Jump, 1704, state);
        if (!handler.TryGet(Term.A(N.Jump), out var fn))
            throw Error(
                N.Jump,
                1,
                1707,
                Term.A(N.NotImplemented)
            );

        return Apply(fn!, state);
    }
}
