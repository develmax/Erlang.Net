using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitRowProjection(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null)
            {
                return false;
            }

            if (ReadNestedLookupResult(function) is { } selection)
            {
                int other = Label();
                EmitFrameAllocation(1, 0);
                owner.EmitConstant(selection.Position, 1);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    2
                );
                owner.EmitConstant(selection.Key, 0);
                EmitBranchCall(selection.Call, location);
                owner.EmitCatchTagTest(0, selection.Outer.Name, other);
                owner.EmitTuplePart(0, 1, 0);
                owner.EmitTupleCheck(0, 2, other);
                owner.EmitTuplePart(0, 0, 1);
                owner.Op(ExactEqualTest, LabelTag, other);
                owner.Operand(XRegisterTag, 1);
                owner.LiteralOperand(selection.Expected);
                EmitOwnedRecordHeap(3, 1);
                owner.EmitTuplePart(0, 1, 0);
                EmitLookupTag(selection.Tag, 0);
                owner.EmitFrameReturn();
                Mark(other);
                owner.EmitConstant(selection.Default, 0);
                owner.EmitFrameReturn();

                return true;
            }

            if (function.Clauses is [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable row, Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Variable index, Erlang.Pattern.Variable replacement]
                        }], Tail: Erlang.Pattern.Variable cursor
                    }],
                    Body: Expr.Call { Arguments: [Expr.Call { Function: AutoImportNames.Setelement } assign, Expr.Variable rest] } next
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable old, Erlang.Pattern.List { Items.Count: 0, Tail: null }],
                    Body: Expr.Variable original
                }]
                && DistinctBindings(
                    row,
                    index,
                    replacement,
                    cursor
                ) && !IsWildcard(old) && old.Name == original.Name
                && MatchesVariables(
                    assign.Arguments,
                    index,
                    row,
                    replacement
                ) && owner.ResolvesErlangBif(assign)
                && rest.Name == cursor.Name && TryResolveOrdinaryCallTarget(next, out _))
            {
                int done = Label();
                owner.EmitNonemptyList(1, done);
                owner.EmitListParts(
                    1,
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    3
                );
                owner.EmitTupleCheck(2, 2, failure);
                EmitFrameAllocation(4, 1);
                SaveOutgoingX(3, 0);
                owner.EmitTuplePart(2, 0, 1);
                owner.EmitTuplePart(2, 1, 2);
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                var updated = EmitBranchCall(assign, location);
                ReloadOutgoingY(0, 1);
                EmitBranchTail(next, 1, updated);
                Mark(done);
                owner.EmitNilTest(XRegisterTag, 1, failure);
                owner.instructions.WriteByte(Return);

                return true;
            }

            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Variable item],
                        Tail: Erlang.Pattern.Variable tail
                    }, ..] parameters, Body: Expr.List { Items: [var projection], Tail: Expr.Call loop }
                },
                { Guard: null, Patterns: [Erlang.Pattern.List { Items.Count: 0, Tail: null }, ..] finish, Body: var answer }]
                || !DistinctBindings(item, tail) || !IndependentVariables(parameters.Skip(1), item, tail)
                || !IndependentVariables(finish.Skip(1)) || !AttributeLiteral.TryNormalizeConstant(answer, out var empty) || empty is not Nil
                || !MatchesVariables(loop.Arguments, [tail, .. parameters.Skip(1).Cast<Erlang.Pattern.Variable>()])
                || !TryResolveOrdinaryCallTarget(loop, out _))
            {
                return false;
            }

            int live = function.Arity;
            Atom? tag = null;
            Action compute;
            BeamSourceLocation prior = location;
            if (live == 1 && projection is Expr.Binary
                {
                    Operator: ErlangOperators.Plus or ErlangOperators.Minus or ErlangOperators.Multiply,
                    Left: Expr.Variable operand, Right: Expr.Literal amount
                } arithmetic && operand.Name == item.Name)
            {
                compute = () =>
                {
                    owner.EmitArithmeticLine(arithmetic.SourceLine, ref prior);
                    owner.Op(GcBifTwo, LabelTag, 0);
                    owner.Operand(BeamWire.UnsignedTag, live + 1);
                    owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, arithmetic.Operator, 2));
                    owner.Operand(XRegisterTag, live);
                    owner.LiteralOperand(amount.Value);
                    owner.Operand(XRegisterTag, live);
                };
            }
            else if (parameters is [_, Erlang.Pattern.Variable source] && !IsWildcard(source)
                && projection is Expr.Tuple
                {
                    Items: [Expr.Literal { Value: Atom wrapper },
                    Expr.Call { Function: AutoImportNames.Element } select]
                }
                && MatchesVariables(select.Arguments, item, source) && owner.ResolvesErlangBif(select))
            {
                tag = wrapper;
                compute = () =>
                {
                    owner.EmitCallLine(select, prior);
                    prior = CallLocation(select, prior);
                    EmitElementInstruction(0);
                    owner.Operand(XRegisterTag, live);
                    owner.Operand(XRegisterTag, 1);
                    owner.Operand(XRegisterTag, live);
                };
            }
            else
            {
                return false;
            }

            int end = Label();
            owner.EmitNonemptyList(0, end);
            owner.EmitListParts(
                0,
                XRegisterTag,
                live,
                XRegisterTag,
                0
            );
            compute();
            EmitFrameAllocation(live + 1, 1);
            SaveOutgoingX(live, 0);
            EmitBranchCall(loop, prior);
            EmitOwnedRecordHeap(ConsHeapWords + (tag is null ? 0 : 3), 1);
            if (tag is not null)
            {
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.LiteralOperand(tag);
                owner.Operand(YRegisterTag, 0);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
            }
            else
            {
                EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
            }
            owner.EmitFrameReturn(1);
            Mark(end);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private sealed record NestedLookupResult(
            Expr.Call Call,
            Term Key,
            Term Position,
            Atom Outer,
            Term Expected,
            Atom Tag,
            Term Default
        );

        private NestedLookupResult? ReadNestedLookupResult(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Literal key, Expr.Literal position, Expr.Variable target] } query,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom outer },
                                Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal expected, Erlang.Pattern.Variable payload] }]
                            }],
                            Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable value] }
                        },
                        { Guard: null, Patterns: [var any], Body: Expr.Literal other }]
                    }
                }]
                || !DistinctBindings(input, payload) || target.Name != input.Name || payload.Name != value.Name
                || !IsWildcard(any) || !TryResolveOrdinaryCallTarget(query, out _))
            {
                return null;
            }

            return new(
                query,
                key.Value,
                position.Value,
                outer,
                expected.Value,
                tag,
                other.Value
            );
        }
    }
}
