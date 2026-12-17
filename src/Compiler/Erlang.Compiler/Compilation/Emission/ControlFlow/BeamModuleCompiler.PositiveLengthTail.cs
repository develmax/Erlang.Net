using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitPositiveLengthTail(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity != 2
                || function.Clauses is not [
                {
                    Guard: { } guard, Patterns: [Erlang.Pattern.Variable items, Erlang.Pattern.Variable state],
                    Body: Expr.Call map
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom absent }, Erlang.Pattern.Variable],
                    Body: Expr.Literal value
                }]
                || !DistinctBindings(items, state) || !absent.Equals(value.Value)
                || !MatchesVariables(map.Arguments, items, state) || !HasOrdinaryClosedTryTarget(map)
                || ReadConjuncts(guard) is not [var type, Expr.Binary
                {
                    Operator: ErlangOperators.Greater,
                    Left: Expr.Call length, Right: Expr.Literal { Value: Integer minimum }
                }]
                || minimum.Value.Sign < 0 || minimum.Value >= long.MaxValue
                || !IsUnaryBif(type, AutoImportNames.IsList, items) || !IsUnaryBif(length, AutoImportNames.Length, items))
            {
                return false;
            }

            int alternate = Label();
            owner.Op(IsList, LabelTag, alternate);
            owner.Operand(XRegisterTag, 0);
            EmitSizeInstruction(length.Function, alternate, 2);
            owner.EmitTypedRegister(0, ProperListTypeBits);
            owner.Operand(XRegisterTag, 2);
            owner.Op(IsGreaterOrEqual, LabelTag, alternate);
            EmitCursorLengthValue(2);
            owner.LiteralOperand(Term.I((long)minimum.Value + 1));
            EmitPreparedTail(map, location);
            Mark(alternate);
            EmitColumnComparison(0, absent, failure);
            owner.instructions.WriteByte(Return);

            return true;
        }
    }
}
