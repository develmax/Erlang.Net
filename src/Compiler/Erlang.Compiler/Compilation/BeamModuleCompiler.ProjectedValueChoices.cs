using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ProjectedValueCall(
            Expr.Call Call,
            Term First,
            Term Second,
            Term? Extra
        );

        private ProjectedValueCall[]? ReadProjectedValueChoices(
            Expr expression,
            Erlang.Pattern.Variable input,
            Erlang.Pattern.Variable[] reserved
        )
        {
            if (expression is not Expr.Case { Value: Expr.Variable source, Clauses.Count: 4 } || source.Name != input.Name
                || ReadInlineValueChoice(expression, reserved, true) is not { } projected
                || ReadInlineValueChoice(expression, reserved, false) is not { } direct)
            {
                return null;
            }

            var alternatives = new[] { projected.Integer, projected.Other, direct.Integer, direct.Other };
            var calls = new ProjectedValueCall[alternatives.Length];
            for (int i = 0; i < alternatives.Length; i++)
            {
                var call = alternatives[i];
                if (call.Arguments is not [_, var a, var b, var c]
                    || !TryFoldSourceConstant(a, out var first) || !TryFoldSourceConstant(b, out var second))
                {
                    return null;
                }

                Term? extra = null;
                if (i >= 2)
                {
                    if (!TryFoldSourceConstant(c, out var constant))
                    {
                        return null;
                    }

                    extra = constant;
                }

                calls[i] = new ProjectedValueCall(
                    call,
                    first,
                    second,
                    extra
                );
            }

            return calls;
        }

        private bool TryEmitProjectedValueChoices(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                { Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Case decision }
                ] || IsWildcard(input) || ReadProjectedValueChoices(decision, input, [input]) is not { } calls)
            {
                return false;
            }

            EmitProjectedValueChoices(calls, tail: true);

            return true;
        }

        private void EmitProjectedValueChoices(ProjectedValueCall[] choices, bool tail)
        {
            int taggedOther = Label();
            int scalar = Label();
            int scalarOther = Label();
            int join = tail ? 0 : Label();
            owner.EmitTupleCheck(0, 3, scalar);
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitTuplePart(0, 2, 0);
            EmitProjectionTest(IsInteger, 0, taggedOther);
            Invoke(choices[0]);
            Mark(taggedOther);
            Invoke(choices[1]);
            Mark(scalar);
            EmitProjectionTest(IsInteger, 0, scalarOther);
            Invoke(choices[2]);
            Mark(scalarOther);
            Invoke(choices[3], true);
            if (!tail)
            {
                Mark(join);
            }

            void Invoke(ProjectedValueCall row, bool last = false)
            {
                owner.EmitConstant(row.Second, 2);
                if (row.Extra is { } extra)
                {
                    owner.EmitConstant(extra, 3);
                }
                else
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        1,
                        XRegisterTag,
                        3
                    );
                }

                owner.EmitConstant(row.First, 1);
                if (tail)
                {
                    EmitPreparedTail(row.Call, location);

                    return;
                }

                owner.InitStackSlot(0);
                EmitBranchCall(row.Call, default);
                if (!last)
                {
                    owner.Op(Jump, LabelTag, join);
                }
            }
        }
    }
}
