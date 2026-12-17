using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // The scalar and the tuple overload use disjoint input domains.
        // Do the receiver check once. Only carry its class when all the
        // remaining alternatives need it before a command.
        private bool TryEmitDimensionColumns(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function))
            {
                return false;
            }

            if (function.Arity == 2 && function.Clauses is [var leading, var other]
                && ReadGuardedLocalForward(leading) is { AddsEmptyList: true, Shapes: [(1, var width)] } relay
                && FlattenForwardConjunction(relay.Tests).ToArray() is [
                    ForwardGuard.Test { Opcode: IsTaggedTuple, Register: 0, Arity: 4, Tag.Name: "wx_ref" } receiver,
                    .. var fields]
                && fields.SequenceEqual(Enumerable.Range(0, width).Select(index =>
                    new ForwardGuard.FieldTest(
                        IsInteger,
                        1,
                        index,
                        2
                    )))
                && ReadWxClassUnionObject(other.Patterns[0]) is { } obj
                && ReadWxTupleInput(other with { Patterns = [new Erlang.Pattern.Variable(obj.Object), other.Patterns[1]] },
                    1, obj.Type) is { } dimensions && dimensions.Width < width
                && Command(
                    other,
                    0,
                    null,
                    true
                ))
            {
                EmitDetailRecordTest(
                    0,
                    4,
                    receiver.Tag!,
                    failure
                );
                EmitProjectionTest(IsTuple, 1, failure);
                int larger = Label();
                int smaller = Label();
                Widths(
                    1,
                    dimensions.Width,
                    smaller,
                    width,
                    larger
                );
                Mark(larger);
                foreach (var test in fields)
                {
                    EmitForwardGuard(test, failure);
                }

                owner.EmitConstant(Nil.Value, relay.Arity);
                owner.Op(TailLocalCall, BeamWire.UnsignedTag, relay.Arity + 1);
                owner.Operand(LabelTag, relay.Entry);
                Mark(smaller);
                EmitTupleFields(dimensions, failure, scratch: 2);
                Command(
                    other,
                    0,
                    null,
                    false
                );

                return true;
            }

            if (function.Arity == 3 && function.Clauses is [var scalar, var options]
                && ReadWxClassUnionObject(scalar.Patterns[0]) is not null && ReadWxClassUnionObject(options.Patterns[0]) is not null
                && scalar.Patterns is [_, Erlang.Pattern.Variable x, Erlang.Pattern.Variable y]
                && scalar.Guard is Expr.Binary { Operator: ErlangOperators.AndAlso } both
                && IsUnaryEntryTest(both.Left, AutoImportNames.IsInteger, x)
                && IsUnaryEntryTest(both.Right, AutoImportNames.IsInteger, y)
                && options.Patterns is [_, _, Erlang.Pattern.Variable list]
                && options.Guard is Expr.Binary { Operator: ErlangOperators.AndAlso } all
                && IsUnaryEntryTest(all.Right, AutoImportNames.IsList, list)
                && ReadWxClassUnionObject(options.Patterns[0]) is { } parent
                && ReadWxTupleInput(
                    options with
                    {
                        Patterns = [new Erlang.Pattern.Variable(parent.Object), options.Patterns[1], list],
                        Guard = all.Left
                    },
                    1,
                    parent.Type
                ) is { } shape
                && Command(
                    scalar,
                    0,
                    3,
                    true
                ) && Command(
                    options,
                    0,
                    3,
                    true,
                    all.Right
                ))
            {
                EmitDetailRecordTest(
                    0,
                    4,
                    Term.A("wx_ref"),
                    failure
                );
                owner.EmitTuplePart(0, 2, 3);
                int tuple = owner.nextLabel + 2;
                EmitProjectionTest(IsInteger, 1, tuple);
                EmitProjectionTest(IsInteger, 2, tuple);
                Command(
                    scalar,
                    0,
                    3,
                    false
                );
                Mark(Label());
                EmitTupleShapeTest(
                    XRegisterTag,
                    1,
                    shape.Width,
                    failure
                );
                EmitTupleFields(shape, failure, scratch: 4);
                Command(
                    options,
                    0,
                    3,
                    false,
                    all.Right
                );

                return true;
            }

            if (function.Arity != 2 || function.Clauses is not [var left, var leftPair, var right, var rightPair]
                || !Dimension(
                    left,
                    0,
                    false,
                    out _
                ) || !Dimension(
                    right,
                    1,
                    false,
                    out _
                )
                || !Dimension(
                    leftPair,
                    0,
                    true,
                    out var a
                ) || !Dimension(
                    rightPair,
                    1,
                    true,
                    out var b
                ))
            {
                return false;
            }

            int alternate = owner.nextLabel + 2;
            EmitDetailRecordTest(
                1,
                4,
                Term.A("wx_ref"),
                alternate
            );
            EmitProjectionTest(IsInteger, 0, alternate);
            Command(
                left,
                1,
                null,
                false
            );
            Mark(Label());
            EmitProjectionTest(IsTuple, 0, failure);
            int record = Label();
            int pair = owner.nextLabel + 5;
            Widths(
                0,
                2,
                pair,
                4,
                record
            );
            Mark(record);
            owner.EmitTuplePart(0, 0, 2);
            owner.EmitAtomTest(2, "wx_ref", failure);
            owner.EmitTuplePart(0, 2, 2);
            int rest = owner.nextLabel + 2;
            EmitProjectionTest(IsInteger, 1, rest);
            Command(
                right,
                0,
                2,
                false
            );
            Mark(Label());
            EmitTupleShapeTest(
                XRegisterTag,
                1,
                2,
                failure
            );
            EmitTupleFields(b!, failure);
            Command(
                rightPair,
                0,
                2,
                false
            );
            Mark(Label());
            EmitDetailRecordTest(
                1,
                4,
                Term.A("wx_ref"),
                failure
            );
            EmitTupleFields(a!, failure, scratch: 2);
            Command(
                leftPair,
                1,
                null,
                false
            );

            return true;

            bool Dimension(
                Clause clause,
                int slot,
                bool structured,
                out WxTupleInput? result
            )
            {
                result = null;
                if (ReadWxClassUnionObject(clause.Patterns[1 - slot]) is not { } bound
                    || clause.Body is not Expr.Sequence { Items.Count: 3 } || !Command(
                        clause,
                        1 - slot,
                        slot == 1 ? 2 : null,
                        true
                    ))
                {
                    return false;
                }

                if (!structured)
                {
                    return clause.Patterns[slot] is Erlang.Pattern.Variable scalarValue
                        && IsUnaryEntryTest(clause.Guard, AutoImportNames.IsInteger, scalarValue);
                }

                var patterns = clause.Patterns.ToArray();
                patterns[1 - slot] = new Erlang.Pattern.Variable(bound.Object);
                result = ReadWxTupleInput(clause with { Patterns = patterns }, slot, bound.Type);

                return result?.Width == 2;
            }

            bool Command(
                Clause clause,
                int register,
                int? type,
                bool validate,
                Expr? guard = null
            ) =>
                TryEmitWxObjectCommand(
                    function with { Clauses = [clause with { Guard = guard }] },
                    sharedType: type,
                    validateOnly: validate,
                    functionFailure: failure,
                    preparedDimension: register
                );

            void Widths(
                int slot,
                int small,
                int first,
                int big,
                int second
            )
            {
                owner.instructions.WriteByte(SelectTupleArity);
                owner.EmitTypedRegister(slot, TupleTypeBits);
                owner.Operand(LabelTag, failure);
                owner.instructions.WriteByte(ExtendedListOperand);
                owner.Operand(BeamWire.UnsignedTag, 4);
                owner.Operand(BeamWire.UnsignedTag, small);
                owner.Operand(LabelTag, first);
                owner.Operand(BeamWire.UnsignedTag, big);
                owner.Operand(LabelTag, second);
            }
        }
    }
}
