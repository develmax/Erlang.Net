using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Project a dynamic tuple position only on its integer edge.
        // A tuple proof annotates element/2 but says nothing about its
        // width, so the BIF must still perform the bounds check.
        private bool TryEmitConditionalElementOffset(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable id, Erlang.Pattern.Variable input],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable key, Value: Expr.Call
                            {
                                Function: AutoImportNames.Element,
                                Arguments: [Expr.Literal { Value: Integer index }, Expr.Variable source]
                            } project
                        },
                            Expr.Match { Pattern: var shape, Value: Expr.Call read } match,
                            Expr.If
                        {
                            Clauses: [
                            {
                                Guard: Expr.Call
                                {
                                    Function: AutoImportNames.IsInteger,
                                    Arguments: [Expr.Variable position]
                                } guard,
                                Body: Expr.Sequence
                                {
                                    Items: [
                                                Expr.Match
                                    {
                                        Pattern: Erlang.Pattern.Variable row,
                                        Value: Expr.Call { Arguments: [Expr.Variable original, Expr.Variable baseIndex] } build
                                    },
                                                Expr.Match
                                    {
                                        Pattern: Erlang.Pattern.Variable field, Value: Expr.Call
                                        {
                                            Function: AutoImportNames.Element,
                                            Arguments: [Expr.Variable atIndex, Expr.Variable tuple]
                                        } element
                                    },
                                                Expr.Match { Pattern: Erlang.Pattern.Variable shift, Value: Expr.If compute },
                                                Expr.Call tail]
                                }
                            },
                            {
                                Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                                Body: var fallback
                            }]
                        }]
                    }
                }]
                || source.Name != input.Name || original.Name != input.Name || !MatchesVariables(read.Arguments, key)
                || !owner.ResolvesErlangBif(project) || !owner.ResolvesErlangBif(guard) || !owner.ResolvesErlangBif(element)
                || !BindColumnCall(ref read) || !BindColumnCall(ref build) || !BindColumnCall(ref tail)
                || atIndex.Name != position.Name || tuple.Name != row.Name
                || !TryFoldSourceConstant(fallback, out var skipped)
                || ReadEventRecord(shape) is not { Alias: null, Fields.Count: 3 } record
                || !record.Fields.TryGetValue(position.Name, out int positionField)
                || !record.Fields.TryGetValue(baseIndex.Name, out int baseField)
                || compute.Clauses is not [
                {
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                        Left: Expr.Variable compared, Right: Expr.Literal { Value: Integer sentinel }
                    } equal,
                    Body: Expr.Literal { Value: Integer fixedShift }
                },
                {
                    Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                    Body: Expr.Binary
                    {
                        Operator: ErlangOperators.Minus,
                        Left: Expr.Binary
                        {
                            Operator: ErlangOperators.Plus,
                            Left: Expr.Literal { Value: Integer delta }, Right: Expr.Variable start
                        } add,
                        Right: Expr.Call { Function: AutoImportNames.Length, Arguments: [Expr.Variable items] } measure
                    } difference
                }]
                || !owner.ResolvesErlangBif(measure) || compared.Name != baseIndex.Name || start.Name != baseIndex.Name
                || !record.Fields.TryGetValue(items.Name, out int listField)
                || positionField >= listField || listField >= baseField
                || !DistinctBindings([id, input, key, row, field, shift, .. record.Fields.Keys.Select(name => new Erlang.Pattern.Variable(name))])
                || !MatchesVariables(
                    tail.Arguments,
                    key,
                    id,
                    row,
                    input,
                    shift,
                    new Erlang.Pattern.Variable(position.Name),
                    field
                ))
            {
                return false;
            }

            int arithmetic = Label();
            int join = Label();
            int skip = Label();
            int invalid = Label();
            owner.EmitCallLine(project, location);
            int bif = owner.Import(ErlangModuleNames.Module, AutoImportNames.Element, 2);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, bif);
            owner.LiteralOperand(index);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            EmitBranchFrame(3, 3);
            owner.MoveToX0(XRegisterTag, 2);
            var at = EmitBranchCall(read, CallLocation(project, location));
            owner.EmitRecordTest(
                invalid,
                XRegisterTag,
                0,
                record.Tag,
                record.Count
            );
            EmitSavedTupleField(
                XRegisterTag,
                0,
                positionField,
                2
            );
            EmitSavedTupleField(
                XRegisterTag,
                0,
                listField,
                1
            );
            owner.Op(IsInteger, LabelTag, skip);
            owner.Operand(YRegisterTag, 2);
            EmitSavedTupleField(
                XRegisterTag,
                0,
                baseField,
                0
            );
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(4, 0);
            at = EmitBranchCall(build, at);

            owner.EmitCallLine(element, at);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, bif);
            owner.EmitTypedRegister(2, IntegerTypeBits, registerTag: YRegisterTag);
            if (HasTupleResult([build], null))
            {
                owner.EmitTypedRegister(0, TupleTypeBits);
            }
            else
            {
                owner.Operand(XRegisterTag, 0);
            }

            owner.Operand(XRegisterTag, 1);
            EmitColumnComparison(
                0,
                sentinel,
                arithmetic,
                equal.Operator == ErlangOperators.NumericEqual ? NumericEqualTest : ExactEqualTest,
                YRegisterTag
            );
            owner.EmitConstant(fixedShift, 4);
            JumpTo(join);
            Mark(arithmetic);

            // Both operands of + have already been evaluated. The
            // addition may still throw before length/1 is reached.
            owner.EmitCallLine(measure, CallLocation(element, at));
            EmitCheckedArithmetic(add.Operator, 2);
            owner.Operand(YRegisterTag, 0);
            owner.LiteralOperand(delta);
            owner.Operand(XRegisterTag, 2);
            EmitSizeInstruction(measure.Function, 0, 3);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(XRegisterTag, 3);
            EmitCheckedArithmetic(difference.Operator, 4);
            owner.EmitTypedRegister(2, NumberTypeBits);
            EmitCursorLengthValue(3);
            owner.Operand(XRegisterTag, 4);

            Mark(join);
            ReloadOutgoingY(2, 5);
            ReloadOutgoingY(4, 3);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                6
            );
            ReloadOutgoingY(5, 1);
            ReloadOutgoingY(3, 0);
            EmitProtectedProjectionTail(tail, 6, CallLocation(measure, at));
            Mark(skip);
            owner.EmitConstant(skipped, 0);
            owner.EmitFrameReturn(6);
            EmitColumnMatchFailure(
                invalid,
                match,
                XRegisterTag,
                0
            );

            return true;
        }
    }
}
