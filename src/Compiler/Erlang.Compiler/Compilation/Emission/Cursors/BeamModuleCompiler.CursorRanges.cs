using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Trace a single argument backwards through direct tail edges. Joining
        // literal seeds before widening positive induction variables keeps the
        // finite range of unchanged sentinels even in mutually recursive loops.
        private (long? Lower, long? Upper)? ReadCursorRange(FunctionDefinition function, int argument)
        {
            var seen = new HashSet<(string, int, int)>();
            var pending = new Queue<(FunctionDefinition Function, int Input)>();
            pending.Enqueue((function, argument));
            bool grows = false;
            bool unknown = false;
            long? lower = null;
            long? upper = null;
            while (pending.TryDequeue(out var edge))
            {
                if (!seen.Add((edge.Function.Name, edge.Function.Arity, edge.Input)))
                {
                    continue;
                }

                if (edge.Function.IsInlineFailure || owner.IsDeclaredNative((edge.Function.Name, edge.Function.Arity))
                    || !HasOnlyLocalCalls(
                        edge.Function,
                        edge.Function.Arity,
                        (caller, call) =>
                    {
                        foreach (var clause in caller.Clauses)
                        {
                            var sequence = clause.Body as Expr.Sequence;
                            Expr end = sequence?.Items[^1] ?? clause.Body;
                            if (ReferenceEquals(end, call))
                            {
                                return Read(
                                    call.Arguments[edge.Input],
                                    caller,
                                    clause,
                                    sequence
                                );
                            }

                            if (end is Expr.Call outer && outer.Arguments.Any(x => ReferenceEquals(x, call))
                                || sequence is not null && sequence.Items.Any(x => x is Expr.Match m && ReferenceEquals(m.Value, call)))
                            {
                                return Read(
                                    call.Arguments[edge.Input],
                                    caller,
                                    clause,
                                    null
                                );
                            }
                        }

                        return false;
                    }
                    ))
                {
                    return null;
                }
            }

            if (!lower.HasValue)
            {
                return null;
            }

            if (unknown || grows && lower <= 0)
            {
                return (null, null);
            }

            return (lower, grows ? null : upper);

            bool Read(
                Expr expression,
                FunctionDefinition caller,
                Clause clause,
                Expr.Sequence? sequence
            )
            {
                if (expression is Expr.Literal { Value: Integer value }
                    && value.Value >= int.MinValue && value.Value <= int.MaxValue)
                {
                    long number = (long)value.Value;
                    lower = Math.Min(lower ?? number, number);
                    upper = Math.Max(upper ?? number, number);

                    return true;
                }

                if (expression is Expr.Binary
                    {
                        Operator: ErlangOperators.Plus, Left: Expr.Variable operand,
                        Right: Expr.Literal { Value: Integer delta }
                    } && delta.Value.Sign > 0)
                {
                    grows = true;

                    return Read(
                        operand,
                        caller,
                        clause,
                        null
                    );
                }

                if (expression is Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable input] } helper
                    && localFunctions.TryGetValue((helper.Function, 1), out var target) && ReadModuloStep(target) is not null)
                {
                    unknown = true;

                    return Read(
                        input,
                        caller,
                        clause,
                        null
                    );
                }

                if (expression is not Expr.Variable variable)
                {
                    return false;
                }

                for (int i = 0; i < clause.Patterns.Count; i++)
                {
                    if (clause.Patterns[i] is Erlang.Pattern.Variable parameter && !IsWildcard(parameter) && parameter.Name == variable.Name)
                    {
                        pending.Enqueue((caller, i));

                        return true;
                    }
                }

                return sequence is { Items: [Expr.Match { Pattern: Erlang.Pattern.Variable saved, Value: var rhs }, _] }
                    && saved.Name == variable.Name && Read(
                        rhs,
                        caller,
                        clause,
                        null
                    );
            }
        }

        private (Expr.Binary Mod, Expr.Binary Difference, Expr.Binary Sum, long Bound)? ReadModuloStep(FunctionDefinition function)
        {
            if (function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input], Body:
                    Expr.Binary
                    {
                        Operator: ErlangOperators.Plus, Right: Expr.Literal { Value: Integer amount },
                        Left: Expr.Binary
                        {
                            Operator: ErlangOperators.Minus, Left: Expr.Variable lhs, Right:
                            Expr.Binary
                            {
                                Operator: ErlangOperators.Remainder, Left: Expr.Variable dividend,
                                Right: Expr.Literal { Value: Integer divisor }
                            } mod
                        } difference
                    } sum
                }]
                || IsWildcard(input) || lhs.Name != input.Name || dividend.Name != input.Name
                || divisor.Value <= 1 || divisor.Value > int.MaxValue || !amount.Equals(divisor))
            {
                return null;
            }

            return (mod, difference, sum, (long)divisor.Value - 1);
        }

        private bool TryEmitModuloStep(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || ReadModuloStep(function) is not { } step
                || ReadCursorRange(function, 0) is not { } range)
            {
                return false;
            }

            var line = location;
            EmitCursorArithmetic(step.Mod, 1, ref line);
            owner.EmitTypedRegister(
                0,
                IntegerTypeBits,
                range.Lower,
                range.Upper
            );
            owner.LiteralOperand(((Expr.Literal)step.Mod.Right).Value);
            owner.Operand(XRegisterTag, 1);
            EmitCursorArithmetic(step.Difference, 2, ref line);
            owner.EmitTypedRegister(
                0,
                IntegerTypeBits,
                range.Lower,
                range.Upper
            );
            owner.EmitTypedRegister(
                1,
                IntegerTypeBits,
                -step.Bound,
                step.Bound
            );
            owner.Operand(XRegisterTag, 0);
            EmitCursorArithmetic(step.Sum, 1, ref line);
            owner.EmitTypedRegister(0, IntegerTypeBits);
            owner.LiteralOperand(((Expr.Literal)step.Sum.Right).Value);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private void EmitCursorArithmetic(Expr.Binary expression, int live, ref BeamSourceLocation at)
        {
            owner.EmitArithmeticLine(expression.SourceLine, ref at);
            owner.Op(GcBifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, live);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, expression.Operator, 2));
        }
    }
}
