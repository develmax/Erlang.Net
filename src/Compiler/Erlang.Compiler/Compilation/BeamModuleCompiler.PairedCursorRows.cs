using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A cons row may be followed by an unconstrained row testing
        // the very same selector. A rejected selector skips both rows.
        // Retry a different guard with the original arguments intact.
        // Skip all remaining rows only for a common failed guard.
        private bool TryEmitPairedCursorRows(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts()
                || function.Arity < 2 || function.Arity + 1 >= FirstReservedXRegister
                || function.Clauses.Count < 3 || function.Clauses.Count % 2 == 0
                || function.Clauses[^1] is not { Guard: null } fallback
                || !HasUnconditionalParameters(fallback))
                return false;

            var end = Exit(fallback, -1);
            if (end is null)
                return false;

            var rows = new List<(Action<int> Head, Term Key, (byte Opcode, int Register)? HitGuard, (byte Opcode, int Register)? MissGuard, Action Hit, Action Miss)>();
            int selector = -1;
            int width = function.Arity;
            for (int i = 0; i < function.Clauses.Count - 1; i += 2)
            {
                var first = function.Clauses[i];
                var second = function.Clauses[i + 1];
                if (first.Patterns[0] is not Erlang.Pattern.List { Items: [Erlang.Pattern.Tuple { Items.Count: > 0 } tuple], Tail: Erlang.Pattern.Variable }
                    || second.Patterns[0] is not Erlang.Pattern.Variable
                    || Exit(first, width + 1) is not { } hit || Exit(second, 0) is not { } miss)
                    return false;

                int column = -1;
                for (int j = 1; j < width; j++)
                {
                    if (first.Patterns[j] is Erlang.Pattern.Variable && second.Patterns[j] is Erlang.Pattern.Variable)
                        continue;

                    if (column >= 0 || first.Patterns[j] is not Erlang.Pattern.Literal { Value: Atom or Integer } a
                        || second.Patterns[j] is not Erlang.Pattern.Literal b || !a.Value.Equals(b.Value))
                        return false;
                    column = j;
                }

                if (column < 0 || selector >= 0 && column != selector)
                    return false;
                selector = column;
                Term key = ((Erlang.Pattern.Literal)first.Patterns[column]).Value;
                if (rows.Any(row => row.Key.Equals(key)))
                    return false;

                var guard = ReadEntryTypeGuard(first, first.Guard);
                var other = ReadEntryTypeGuard(second, second.Guard);
                if (guard is null && first.Guard is not null || other is null && second.Guard is not null)
                    return false;

                Action<int> test;
                if (tuple.Items.All(item => item is Erlang.Pattern.Literal { Value: Atom or Integer or Nil }))
                {
                    var literal = new TupleTerm(tuple.Items.Cast<Erlang.Pattern.Literal>().Select(item => item.Value).ToArray());
                    test = fail => Equal(width, literal, fail);
                }
                else if (tuple.Items is [Erlang.Pattern.Literal { Value: Atom tag }, ..]
                    && tuple.Items.Skip(1).All(item => item is Erlang.Pattern.Variable v && IsWildcard(v)))
                    test = fail => EmitDetailRecordTest(
                        width,
                        tuple.Items.Count,
                        tag,
                        fail
                    );
                else
                    return false;
                rows.Add((test, key, guard, other, hit, miss));
            }

            int[] labels = Enumerable.Range(0, rows.Count * 2).Select(_ => Label()).ToArray();
            int reject = labels[^1];
            for (int i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                int next = labels[i * 2 + 1];
                int retry = labels[i * 2];
                owner.EmitNonemptyList(0, retry);
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    width,
                    XRegisterTag,
                    width + 1
                );
                row.Head(retry);
                Select(row.HitGuard, row.HitGuard == row.MissGuard ? next : retry);
                row.Hit();
                Mark(retry);
                Select(row.MissGuard, next);
                row.Miss();
                Mark(next);

                void Select((byte Opcode, int Register)? guard, int guardFailure)
                {
                    Equal(selector, row.Key, next);
                    if (guard is { } check)
                    {
                        bool shared = guardFailure == next && rows.Skip(i + 1).All(later => later.HitGuard == guard && later.MissGuard == guard);
                        owner.Op(check.Opcode, LabelTag, shared ? reject : guardFailure);
                        owner.Operand(XRegisterTag, check.Register);
                    }
                }
            }
            end();

            return true;

            void Equal(int register, Term literal, int failure)
            {
                owner.Op(ExactEqualTest, LabelTag, failure);
                owner.Operand(XRegisterTag, register);
                owner.LiteralOperand(literal);
            }

            Action? Exit(Clause row, int tail)
            {
                var scope = new CursorBindings();
                for (int i = 0; i < row.Patterns.Count; i++)
                {
                    var item = row.Patterns[i];
                    bool cons = i == 0 && tail > 0;
                    if (cons)
                        item = ((Erlang.Pattern.List)item).Tail!;
                    if (item is Erlang.Pattern.Variable variable && !IsWildcard(variable)
                        && !scope.Bind(variable, cons ? tail : i))
                        return null;
                }

                return ReadCursorExit(row.Body, scope) is { } plan && plan.Steps.All(step => step.Effect is null)
                    ? PlanCursorExit(plan) : null;
            }
        }
    }
}
