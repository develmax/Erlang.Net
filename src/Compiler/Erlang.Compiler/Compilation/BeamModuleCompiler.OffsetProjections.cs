using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record OffsetProjection(
            int Field,
            Expr.Binary Change,
            Term Offset,
            Expr.Binary Divide,
            Integer Divisor
        );

        // Sequential constant aliases are folded only for fresh bindings.
        // Keep the tuple in X0 until its last projected use. The first
        // arithmetic operation proves a number, not an integer, for div.
        private bool TryEmitOffsetProjections(FunctionDefinition function)
        {
            if (!owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled || owner.OnLoadFunction is not null
                || recursiveClosure is not { SelfName: null, GuardFailure: null }
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable receiver,
                    Erlang.Pattern.Variable unused, Erlang.Pattern.Variable saved, Erlang.Pattern.Variable detail],
                    Body: Expr.Sequence
                    {
                        Items: [.., Expr.Call
                        {
                            Arguments: [
                        Expr.Variable target, var options, Expr.Variable last]
                        } setup,
                    Expr.Match { Pattern: Erlang.Pattern.Tuple tuple, Value: Expr.Call read } split,
                    Expr.Call { Arguments: [Expr.Variable objectName, var left, var right] } apply,
                    Expr.Match { Pattern: Erlang.Pattern.Variable next, Value: Expr.Call acquire },
                    Expr.Call use, Expr.Literal result]
                    } sequence
                } row]
                || !HasUnconditionalParameters(row) || !DistinctBindings(receiver, saved, detail)
                || target.Name != receiver.Name || objectName.Name != receiver.Name || last.Name != detail.Name
                || !MatchesVariables(read.Arguments, receiver, detail) || !MatchesVariables(acquire.Arguments, receiver)
                || !MatchesVariables(use.Arguments, next, saved) || !TryResolveOrdinaryCallTarget(setup, out _)
                || !TryResolveOrdinaryCallTarget(read, out _) || !TryResolveOrdinaryCallTarget(apply, out _)
                || !TryResolveOrdinaryCallTarget(acquire, out _) || !TryResolveOrdinaryCallTarget(use, out _))
            {
                return false;
            }

            var names = row.Patterns.SelectMany(Semantics.Variables).ToHashSet(StringComparer.Ordinal);
            var constants = new Dictionary<string, Term>(StringComparer.Ordinal);
            foreach (var expression in sequence.Items.SkipLast(6))
            {
                if (expression is not Expr.Match || !Define(expression, out _))
                {
                    return false;
                }
            }

            if (!AttributeLiteral.TryNormalizeConstant(options, out var argument, constants))
            {
                return false;
            }

            var fields = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < tuple.Items.Count; i++)
            {
                if (tuple.Items[i] is not Erlang.Pattern.Variable field)
                {
                    return false;
                }

                if (!IsWildcard(field))
                {
                    if (!names.Add(field.Name))
                    {
                        return false;
                    }

                    fields.Add(field.Name, i);
                }
            }

            if (!BindOnce(names, next) || Read(left) is not { } a || Read(right) is not { } b || a.Field == b.Field)
            {
                return false;
            }

            EmitFrameAllocation(4, 3);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(0, 2);
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                2
            );
            owner.EmitConstant(argument, 1);
            var at = EmitBranchCall(setup, location);
            ReloadOutgoingY(0, 1);
            EmitRangeTrim(1, 2);
            ReloadOutgoingY(1, 0);
            at = EmitBranchCall(read, at);
            int bad = Label();
            EmitTupleArityGuard(0, tuple.Items.Count, bad);
            Emit(a, 1, 1);
            Emit(b, 0, 2);
            ReloadOutgoingY(1, 0);
            at = EmitBranchCall(apply, at);
            ReloadOutgoingY(1, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 1);
            at = EmitBranchCall(acquire, at);
            ReloadOutgoingY(0, 1);
            EmitRangeTrim(1, 0);
            EmitBranchCall(use, at);
            owner.EmitConstant(result.Value, 0);
            owner.EmitFrameReturn(0);
            EmitBinaryDetailBadMatch(bad, split, read);

            return true;

            bool Define(Expr expression, out Term literal)
            {
                if (expression is not Expr.Match match)
                {
                    return AttributeLiteral.TryNormalizeConstant(expression, out literal, constants);
                }

                if (!Define(match.Value, out literal) || match.Pattern is not Erlang.Pattern.Variable variable
                    || !BindOnce(names, variable))
                {
                    return false;
                }

                constants.Add(variable.Name, literal);

                return true;
            }

            OffsetProjection? Read(Expr expression) =>
                expression is Expr.Binary
                {
                    Operator: ErlangOperators.IntegerDivide,
                    Left: Expr.Binary
                    {
                        Operator: ErlangOperators.Plus or ErlangOperators.Minus,
                        Left: Expr.Variable field, Right: var displacement
                    } change,
                    Right: Expr.Literal { Value: Integer divisor }
                } divide
                && fields.TryGetValue(field.Name, out int position) && !divisor.Value.IsZero
                && AttributeLiteral.TryNormalizeConstant(displacement, out var offset, constants) && offset is Integer
                    ? new(
                        position,
                        change,
                        offset,
                        divide,
                        divisor
                    ) : null;

            void Emit(OffsetProjection projection, int input, int output)
            {
                owner.EmitTuplePart(0, projection.Field, input);
                owner.EmitArithmeticLine(projection.Change.SourceLine, ref at);
                EmitChainArithmetic(projection.Change.Operator, 2);
                owner.Operand(XRegisterTag, input);
                owner.LiteralOperand(projection.Offset);
                owner.Operand(XRegisterTag, input);
                owner.EmitArithmeticLine(projection.Divide.SourceLine, ref at);
                EmitChainArithmetic(projection.Divide.Operator, 2);
                owner.EmitTypedRegister(input, NumberTypeBits);
                owner.LiteralOperand(projection.Divisor);
                owner.Operand(XRegisterTag, output);
            }
        }
    }
}
