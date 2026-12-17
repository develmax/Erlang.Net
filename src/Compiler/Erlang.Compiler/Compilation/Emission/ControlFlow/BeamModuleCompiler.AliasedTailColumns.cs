using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Normalize a mixed selector column before ordering either subtable.
        // A numeric row that has the same local tail as the default requires
        // no entry. The other rows must remain calls (including self calls).
        private bool TryEmitAliasedTailColumn(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity < 2
                || function.Clauses is not [.., { Guard: null, Body: Expr.Call fallback } last]
                || !HasUnconditionalParameters(last) || !ReadAlias(last, fallback, out var preferred))
            {
                return false;
            }

            int column = function.Arity - 1;
            var numeric = new SortedDictionary<System.Numerics.BigInteger, (Integer Key, Atom Alias, Expr.Call Call)>();
            var symbolic = new SortedDictionary<Atom, Expr.Call>(AtomDispatchOrder);
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (row is not { Guard: null, Patterns: [.., Erlang.Pattern.Literal selector], Body: Expr.Call call }
                    || row.Patterns.Take(column).Any(input => input is not Erlang.Pattern.Variable)
                    || !HasUnconditionalParameters(row with { Patterns = row.Patterns.Take(column).ToArray() }))
                {
                    return false;
                }

                switch (selector.Value)
                {
                    case Atom key when MatchesVariables(call.Arguments,
                            row.Patterns.Take(column).Cast<Erlang.Pattern.Variable>().ToArray())
                        && TryResolveOrdinaryCallTarget(call, out var target) && target is not null
                        && symbolic.TryAdd(key, call with { Module = target }):
                        break;
                    case Integer integer when ReadAlias(row, call, out var alias)
                        && numeric.TryAdd(integer.Value, (integer, alias, call)):
                        break;
                    default:
                        return false;
                }
            }

            var remaining = numeric.Values.Where(row => row.Alias.Name != preferred.Name).Reverse().ToArray();
            if (symbolic.Count < 2 || remaining.Length < 2 || !symbolic.ContainsKey(preferred)
                || numeric.Values.Any(item => !symbolic.ContainsKey(item.Alias))
                || remaining.Select(item => item.Alias.Name).Distinct(StringComparer.Ordinal).Count() != remaining.Length)
            {
                return false;
            }

            var atoms = symbolic.Reverse().Select(pair => (pair.Key, Call: pair.Value, Entry: Label())).ToArray();
            int integers = Label();
            var numbers = remaining.Select(item => (item.Key, item.Alias, item.Call, Entry: Label())).ToArray();
            int other = Label();
            owner.Op(IsAtom, LabelTag, integers);
            owner.Operand(XRegisterTag, column);
            EmitAtomMatrixSelection(
                column,
                other,
                atoms.Reverse().Select(row => (row.Key, row.Entry)),
                AtomTypeBits
            );
            foreach (var row in atoms)
            {
                Mark(row.Entry);
                EmitRegisterTailTarget(row.Call, column);
            }

            Mark(integers);
            owner.EmitMembershipSelect(column, other, numbers.Reverse().Select(row => ((Term)row.Key, row.Entry)));
            foreach (var row in numbers)
            {
                Mark(row.Entry);
                owner.EmitConstant(row.Alias, column);
                EmitRegisterTailTarget(row.Call, function.Arity);
            }

            Mark(other);
            owner.EmitConstant(preferred, column);
            EmitRegisterTailTarget(fallback, function.Arity);

            return true;

            bool ReadAlias(Clause row, Expr.Call call, out Atom alias)
            {
                alias = null!;
                if (!HasOrdinaryClosedTryTarget(call) || call.Function != function.Name
                    || call.Arguments.Count != function.Arity || call.Arguments[^1] is not Expr.Literal { Value: Atom key }
                    || row.Patterns.SkipLast(1).Any(item => item is not Erlang.Pattern.Variable)
                    || !MatchesVariables(call.Arguments.SkipLast(1).ToArray(), row.Patterns.SkipLast(1).Cast<Erlang.Pattern.Variable>().ToArray()))
                {
                    return false;
                }

                alias = key;

                return true;
            }
        }
    }
}
