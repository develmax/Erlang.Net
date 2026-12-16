using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record InlineValueChoice(Expr Input, Expr.Call Integer, Expr.Call Other);
        private sealed record MeasuredCheck(Expr.Call Measure, Expr.Call Call, Term? Extra);

        // Keep the argument evaluation introduced by the inliner. A known
        // scalar cannot match an earlier tuple arm and a just-built tuple
        // selects the first compatible arity. Drop a guard only for an
        // actual integer BIF result or a proven list result.
        private InlineValueChoice? ReadInlineValueChoice(Expr expression, Erlang.Pattern.Variable[] reserved, bool project)
        {
            Expr source;
            IReadOnlyList<Clause> rows;
            if (expression is Expr.Sequence
                {
                    Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable temp, Value: var value },
                    Expr.Case { Value: Expr.Variable tested, Clauses: var branches }
                ]
                } && !IsWildcard(temp) && tested.Name == temp.Name
                && !reserved.Any(v => v.Name == temp.Name))
            {
                source = value;
                rows = branches;
                reserved = [.. reserved, temp];
            }
            else if (expression is Expr.Case direct)
            {
                source = direct.Value;
                rows = direct.Clauses;
            }
            else
            {
                return null;
            }

            // A false integer test must reach the unconditional row with
            // the same projection, with no intervening guard or effects.
            int index = 0;
            if (!project)
            {
                while (index < rows.Count && rows[index].Patterns is [Erlang.Pattern.Tuple])
                {
                    index++;
                }
            }

            if (index + 1 >= rows.Count || rows[index] is not
                {
                    Patterns: [var first], Guard: var guard, Body: Expr.Call typed
                }
                || rows[index + 1] is not { Patterns: [var second], Guard: null, Body: Expr.Call other }
                || !HasOrdinaryClosedTryTarget(typed) || !HasOrdinaryClosedTryTarget(other)
                || !ReadProjection(first, typed, out var subject) || !ReadProjection(second, other, out _)
                || !IsUnaryBif(guard, AutoImportNames.IsInteger, subject))
            {
                return null;
            }

            return new InlineValueChoice(source, typed, other);

            bool ReadProjection(Pattern pattern, Expr.Call target, out Erlang.Pattern.Variable field)
            {
                field = null!;
                if (target.Arguments is not [Expr.Variable selected, ..])
                {
                    return false;
                }

                if (!project)
                {
                    if (pattern is not Erlang.Pattern.Variable raw || IsWildcard(raw) || raw.Name != selected.Name
                        || reserved.Any(v => v.Name == raw.Name))
                    {
                        return false;
                    }

                    field = raw;

                    return true;
                }

                if (pattern is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable tag, Erlang.Pattern.Variable line, Erlang.Pattern.Variable input] }
                    || source is not (Expr.Tuple { Items.Count: 3 } or Expr.Variable) || !IndependentVariables(
                        reserved,
                        tag,
                        line,
                        input
                    )
                    || !DistinctBindings(input, line) || selected.Name != input.Name
                    || target.Arguments is not [_, _, _, Expr.Variable context] || context.Name != line.Name)
                {
                    return false;
                }

                field = input;

                return true;
            }
        }

        private MeasuredCheck? ReadMeasuredCheck(Expr item, Erlang.Pattern.Variable[] live, Erlang.Pattern.Variable[] parameters)
        {
            if (item is Expr.Call { Arguments: [Expr.Call measured, ..] } direct
                && HasOrdinaryClosedTryTarget(direct) && MatchesVariables(direct.Arguments.Skip(1).ToArray(), parameters))
            {
                return new MeasuredCheck(measured, direct, null);
            }

            if (ReadInlineValueChoice(item, live, false) is not { Input: Expr.Call count, Integer: var check }
                || check.Arguments.Count != parameters.Length + 2
                || !MatchesVariables(check.Arguments.Skip(1).Take(parameters.Length).ToArray(), parameters)
                || !TryFoldSourceConstant(check.Arguments[^1], out var extra))
            {
                return null;
            }

            return new MeasuredCheck(count, check, extra);
        }
    }
}
