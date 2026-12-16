using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private (byte Opcode, int Register)[]? ReadConjunctiveEntryTests(Clause row)
        {
            var tests = new List<(byte Opcode, int Register)>();

            return IndependentVariables(row.Patterns) && row.Guard is not null && Collect(row.Guard)
                ? tests.ToArray() : null;

            bool Collect(Expr expression)
            {
                if (expression is Expr.Binary { Operator: ErlangOperators.AndAlso } both)
                {
                    return Collect(both.Left) && Collect(both.Right);
                }

                if (ReadEntryTypeGuard(row, expression) is not { } test)
                {
                    return false;
                }

                tests.Add(test);

                return true;
            }
        }

        private Action? PlanInsertedTail(Clause row)
        {
            if (row.Body is not Expr.Call call || !IndependentVariables(row.Patterns) || row.Patterns.Any(IsWildcard)
                || !TryResolveOrdinaryCallTarget(call, out _) || call.Arguments.Count >= FirstReservedXRegister)
            {
                return null;
            }

            int count = row.Patterns.Count;
            if (call.Arguments.Count == count && MatchesVariables(call.Arguments, row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray()))
            {
                return () => EmitPreparedTail(call, location);
            }

            if (call.Arguments.Count != count + 1)
            {
                return null;
            }

            int slot = call.Arguments.TakeWhile(value => value is Expr.Variable).Count();
            if (slot > count || !TryFoldSourceConstant(call.Arguments[slot], out var literal)
                || !MatchesVariables(call.Arguments.Where((_, i) => i != slot).ToArray(), row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray()))
            {
                return null;
            }

            return () =>
            {
                for (int i = count; i > slot; i--)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        i - 1,
                        XRegisterTag,
                        i
                    );
                }
                owner.EmitConstant(literal, slot);
                EmitPreparedTail(call, location);
            };
        }

        // Hoist only an identical prefix of pure type tests. A failed common
        // test rejects every row. A failed suffix advances in clause order.
        private bool TryEmitCommonGuardTails(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Clauses.Count < 2
                || function.Arity >= FirstReservedXRegister - 1)
            {
                return false;
            }

            var rows = new List<((byte Opcode, int Register)[] Tests, Action Emit)>();
            foreach (var row in function.Clauses)
            {
                if (ReadConjunctiveEntryTests(row) is not { Length: > 1 } tests || PlanInsertedTail(row) is not { } emit)
                {
                    return false;
                }

                rows.Add((tests, emit));
            }

            int shared = 0;
            while (rows.All(row => row.Tests.Length > shared && row.Tests[shared] == rows[0].Tests[shared]))
            {
                shared++;
            }

            if (shared == 0 || rows.Any(row => row.Tests.Length == shared))
            {
                return false;
            }

            foreach (var (test, register) in rows[0].Tests.Take(shared))
            {
                EmitProjectionTest(test, register, failure);
            }

            for (int index = 0; index < rows.Count; index++)
            {
                int next = index == rows.Count - 1 ? failure : Label();
                foreach (var (test, register) in rows[index].Tests.Skip(shared))
                {
                    EmitProjectionTest(test, register, next);
                }
                rows[index].Emit();
                if (next != failure)
                {
                    Mark(next);
                }
            }

            return true;
        }
    }
}
