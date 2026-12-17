using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProjectedTypePredicate(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple tuple],
                    Body: Expr.Call { Arguments: [Expr.Variable input] } predicate
                },
                { Guard: null, Patterns: [Erlang.Pattern.Variable], Body: Expr.Literal fallback }]
                || !IndependentVariables(tuple.Items) || input.Name == VariableScopeNames.Wildcard
                || !IsTotalTypeGuard(predicate))
            {
                return false;
            }

            int index = tuple.Items.ToList().FindIndex(item => item is Erlang.Pattern.Variable variable && variable.Name == input.Name);
            if (index < 0)
            {
                return false;
            }

            int reject = Label();
            EmitTupleArityGuard(0, tuple.Items.Count, reject);
            owner.EmitTuplePart(0, index, 0);
            EmitUnaryPredicate(predicate.Function);
            Mark(reject);
            owner.EmitLiteralReturn(fallback.Value);

            return true;
        }

        private bool TryEmitProjectionPredicateResult(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)))
                return false;

            if (function.Clauses is [
                {
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                        Left: Expr.Variable field, Right: Expr.Variable bound
                    } check,
                    Patterns: [Erlang.Pattern.Tuple tuple, Erlang.Pattern.Variable key],
                    Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable other, Erlang.Pattern.Variable extra],
                    Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } } fallback
                }]
                && !IsWildcard(key) && key.Name == bound.Name && field.Name != VariableScopeNames.Wildcard
                && IndependentVariables(tuple.Items, key) && IndependentVariables([other, extra])
                && tuple.Items.Any(p => p is Erlang.Pattern.Variable projected && projected.Name == field.Name))
            {
                int index = tuple.Items.ToList().FindIndex(p => p is Erlang.Pattern.Variable projected && projected.Name == field.Name);
                int reject = Label();
                EmitTupleArityGuard(0, tuple.Items.Count, reject);
                owner.EmitTuplePart(0, index, 0);
                owner.Op(BifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, check.Operator, 2));
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);
                owner.instructions.WriteByte(Return);
                Mark(reject);
                owner.EmitConstant(fallback.Value, 0);
                owner.instructions.WriteByte(Return);

                return true;
            }

            if (recursiveClosure is not null || function.Clauses is not [
                { Guard: null, Patterns: [var nil], Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } } },
                {
                    Guard: Expr.Call test, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail }],
                    Body: Expr.Call recur
                },
                { Guard: null, Patterns: [Erlang.Pattern.Variable], Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } } no }]
                || !IsEmptyListPattern(nil) || !DistinctBindings(head, tail) || !IsUnaryEntryTest(test, test.Function, head)
                || !MatchesVariables(recur.Arguments, tail) || !TryResolveOrdinaryCallTarget(recur, out _))
                return false;

            if (test.Function is not (AutoImportNames.IsTuple or AutoImportNames.IsList or AutoImportNames.IsInteger or AutoImportNames.IsAtom
                or AutoImportNames.IsBinary or AutoImportNames.IsFloat or AutoImportNames.IsMap))
                return false;

            int fail = Label();
            int empty = Label();
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            EmitProjectionTest(TypeGuardOpcode(test), 1, fail);
            EmitPreparedTail(recur, location);
            Mark(fail);
            owner.EmitConstant(no.Value, 0);
            owner.instructions.WriteByte(Return);
            Mark(empty);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.ExactEqual, 2));
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(Nil.Value);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }
    }
}
