using static Erlang.Tests.RandContractNames;

namespace Erlang.Tests;

internal sealed partial class RandContract
{
    private static async Task CheckHandlerOwnership(ProcessContext caller)
    {
        var vm = caller.Runtime;
        var initial = (TupleTerm)await vm.Modules.Call(
            caller,
            Module,
            SeedS,
            Term.A(ReplaceAlgorithm),
            SeedTuple()
        );
        var fields = ((MapTerm)initial.Items[0]).Entries.ToDictionary(item => item.Key, item => item.Value);
        var original = (FunctionTerm)fields[Term.A(UniformN)];
        int calls = 0;
        // This host-supplied delegate has matching local metadata but its
        // implementation and return value belong to the caller.
        fields[Term.A(UniformN)] = new FunctionTerm(
            original.LocalIdentity!,
            original.Arity,
            [],
            (_, args) =>
        {
            ++calls;

            return ValueTask.FromResult<Term>(Term.Tuple(Term.A(Override), args[1]));
        }
        );
        var state = Term.Tuple(new MapTerm(fields), initial.Items[1]);
        var result = await vm.Modules.Call(
            caller,
            Module,
            UniformS,
            Term.I(Range),
            state
        );
        Require(calls == 1 && result.Equals(Term.Tuple(Term.A(Override), state)));

        fields[Term.A(Uniform)] = original;
        var wrong = Term.Tuple(new MapTerm(fields), initial.Items[1]);
        try
        {
            _ = await vm.Modules.Call(
                caller,
                Module,
                UniformS,
                wrong
            );
        }
        catch (ErlangException error) when (error.ExceptionClass == Error)
        {
            var expected = Term.Tuple(Term.A(ErlangErrorReasons.BadArity), Term.Tuple(original, Term.List(wrong)));
            Require(error.Reason.Equals(expected));

            return;
        }
        throw new InvalidDataException(Failure);
    }

    private static MapTerm Handler(string kind)
    {
        var entries = new Dictionary<Term, Term> { [Term.A(RandContractNames.Type)] = Term.A(Plugin) };

        void Add(string key, int arity, Func<IReadOnlyList<Term>, Term> body)
            => entries[Term.A(key)] = new FunctionTerm(arity, (_, args) => ValueTask.FromResult(body(args)));

        static Term Advance(IReadOnlyList<Term> args, int offset)
        {
            var input = (TupleTerm)args[^1];

            return Term.Tuple(input.Items[0], new Integer(((Integer)input.Items[1]).Value + offset));
        }

        switch (kind)
        {
            case Failing:
                Add(Uniform, 1, _ => throw new ErlangException(Term.A(UserThrow), Throw));
                Add(UniformN, 2, _ => throw new ErlangException(Term.A(UserExit), Exit));
                Add(Bytes, 2, _ => throw new ErlangException(Term.A(UserError)));
                break;
            case Override:
                entries[Term.A(Bits)] = Term.I(1);
                entries[Term.A(Next)] = Term.A(Bad);
                Add(Uniform, 1, args => Term.Tuple(new FloatTerm(0.25), Advance(args, 1)));
                Add(UniformN, 2, args => Term.Tuple(args[0], Advance(args, 2)));
                Add(Bytes, 2, args => Term.Tuple(new BitString(new byte[] { 0, (byte)((Integer)args[0]).Value }), Advance(args, 3)));
                Add(Jump, 1, args => Advance(args, 4));
                break;
            default:
                if (kind is Bits or Small or Wrong or Malformed) entries[Term.A(Bits)] = Term.I(kind == Small ? 8 : 58);
                if (kind is Bits or Small) entries[Term.A(Weak)] = Term.I(kind == Small ? 2 : 1);
                if (kind is Empty or Narrow)
                {
                    entries[Term.A(Bits)] = Term.I(1);
                    entries[Term.A(Weak)] = Term.I(kind == Empty ? 1 : 2);
                }
                if (kind == Max) entries[Term.A(Max)] = Term.I((1L << 58) - 1);
                if (kind == Wrong) entries[Term.A(Next)] = Term.A(Bad);
                else if (kind == Malformed) Add(Next, 1, _ => Term.A(Malformed));
                else Add(
                    Next,
                    1,
                    args => args[0] is Cons cell ? Term.Tuple(cell.Head, cell.Tail)
                    : throw new ErlangException(ErlangErrorReasons.FunctionClause)
                );
                break;
        }

        return new MapTerm(entries);
    }
}
