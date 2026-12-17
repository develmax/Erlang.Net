using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private static Atom? ReadAtomOrTaggedIdentity(FunctionDefinition function)
        {
            if (function.Clauses is not [
                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }], Body: Expr.Literal scalar },
                { Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal tag, var any] }], Body: Expr.Literal pair }
                ] || !IsEffectWildcard(any) || !key.Equals(tag.Value) || !key.Equals(scalar.Value) || !key.Equals(pair.Value))
            {
                return null;
            }

            return key;
        }

        private bool TryEmitValidatedPair(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function))
            {
                return false;
            }

            if (ReadAtomOrTaggedIdentity(function) is { } atom)
            {
                int scalar = Label();
                EmitProjectionTest(IsTuple, 0, scalar);
                owner.Op(IsTaggedTuple, LabelTag, failure);
                owner.EmitTypedRegister(0, TupleTypeBits);
                owner.Operand(BeamWire.UnsignedTag, 2);
                owner.LiteralOperand(atom);
                owner.EmitLiteralReturn(atom);
                Mark(scalar);
                owner.EmitAtomTest(0, atom.Name, failure);
                owner.instructions.WriteByte(Return);

                return true;
            }

            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable state],
                    Body: Expr.Tuple
                    {
                        Items: [
                        Expr.Call { Arguments: [Expr.Call { Arguments: [Expr.Variable arg] } prepare] } check,
                        Expr.Variable retained
                    ]
                    }
                }] || input.Name != arg.Name || state.Name != retained.Name || !DistinctBindings(input, state)
                || !TryResolveOrdinaryCallTarget(prepare, out _) || !HasOrdinaryClosedTryTarget(check)
                || ReadAtomOrTaggedIdentity(localFunctions[(check.Function, 1)]) is not { } constant)
            {
                return false;
            }

            EmitFrameAllocation(2, 1);
            SaveOutgoingX(1, 0);
            var previous = EmitBranchCall(prepare, location);
            EmitBranchCall(check, previous);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(constant);
            owner.Operand(YRegisterTag, 0);
            owner.EmitFrameReturn(1);

            return true;
        }

        private bool TryEmitGuardedArgumentTuple(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [var primary, var alternative]
                || primary.Guard is null || alternative.Guard is not Expr.Binary
                {
                    Operator: ErlangOperators.AndAlso,
                    Left: Expr.Binary { Operator: ErlangOperators.OrElse, Left: var left, Right: var right }, Right: var post
                }
                || !ReturnsArguments(primary) || !ReturnsArguments(alternative)
                || PredicateConjuncts(primary.Guard).ToArray() is not [var first, var second, Expr.Binary
                {
                    Operator: ErlangOperators.ExactEqual, Left: Expr.Call { Arguments: [Expr.Variable tested] } size,
                    Right: Expr.Literal { Value: Integer count }
                }]
                || ReadEntryTypeGuard(primary, first) is not { } check
                || ReadEntryTypeGuard(primary, second) is not { Opcode: IsTuple } tuple
                || !owner.ResolvesErlangBif(size) || size.Function != AutoImportNames.TupleSize
                || primary.Patterns[tuple.Register] is not Erlang.Pattern.Variable field || tested.Name != field.Name
                || count.Value < 0 || count.Value > FirstReservedXRegister
                || ReadEntryTypeGuard(alternative, left) is not { } a
                || ReadEntryTypeGuard(alternative, right) is not { } b
                || ReadEntryTypeGuard(alternative, post) is not { } both)
            {
                return false;
            }

            int other = Label();
            int retry = Label();
            int accepted = Label();
            EmitProjectionTest(check.Opcode, check.Register, other);
            owner.EmitTupleCheck(tuple.Register, (int)count.Value, other);
            ReturnTuple();
            Mark(other);
            EmitProjectionTest(a.Opcode, a.Register, retry);
            owner.Op(Jump, LabelTag, accepted);
            Mark(retry);
            EmitProjectionTest(b.Opcode, b.Register, failure);
            Mark(accepted);
            EmitProjectionTest(both.Opcode, both.Register, failure);
            ReturnTuple();

            return true;

            bool ReturnsArguments(Clause clause) => HasUnconditionalParameters(clause)
                && clause.Body is Expr.Tuple result && MatchesVariables(result.Items, clause.Patterns.Cast<Erlang.Pattern.Variable>().ToArray());

            void ReturnTuple()
            {
                EmitOwnedRecordHeap(function.Arity + 1, function.Arity);
                owner.EmitTupleHeader(XRegisterTag, function.Arity);
                for (int i = 0; i < function.Arity; i++)
                {
                    owner.Operand(XRegisterTag, i);
                }

                owner.instructions.WriteByte(Return);
            }
        }
    }
}
