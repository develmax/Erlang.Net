using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitWrappedFieldList(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [AliasPattern alias], Tail: Erlang.Pattern.Variable rest }],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable wrapped, Value: var constructed },
                            Expr.List
                        {
                            Items: [Expr.RecordUpdate
                            {
                                Value: Expr.Variable record, Fields: [{ Value: Expr.Variable replacement } field]
                            } update],
                            Tail: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable next] } recurse
                        }
                        ]
                    }
                },
                { Guard: null, Patterns: [var empty], Body: var end }
            ] || !IsEmptyListPattern(empty) || !IsNilExpression(end) || recurse.Function != function.Name
                || next.Name != rest.Name || replacement.Name != wrapped.Name
                || !TryReadPatternAlias(alias, out var source, out var shape) || shape is not Erlang.Pattern.Tuple tuple
                || !ReadOnlyField(tuple, out int index, out var tag) || tuple.Items[index] is not Erlang.Pattern.Variable original
                || !DistinctBindings(
                    source,
                    original,
                    rest,
                    wrapped
                ) || source.Name != record.Name
                || update.Name != tag.Name || update.Arity != tuple.Items.Count || field.Index != index)
            {
                return false;
            }

            var wrapper = constructed switch
            {
                Expr.RecordConstruction { Wildcard: null } created => RecordExpressions.Create(created),
                Expr.Tuple product => product,
                _ => null
            };
            if (wrapper is null || !wrapper.Items.Any(item => item is Expr.Variable)
                || wrapper.Items.Any(item => item is Expr.Variable value
                    ? value.Name != original.Name : !AttributeLiteral.TryNormalizeConstant(item, out _)))
            {
                return false;
            }

            int failed = owner.nextLabel - 2;
            int nil = Label();
            owner.EmitNonemptyList(0, nil);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.EmitRecordTest(
                failed,
                XRegisterTag,
                1,
                tag,
                tuple.Items.Count
            );
            EmitFrameAllocation(3, 1, tuple.Items.Count + wrapper.Items.Count + 2);
            EmitFrameInitialization(0, 1);
            owner.EmitTuplePart(1, index, 0);
            owner.EmitTupleHeader(XRegisterTag, wrapper.Items.Count);
            foreach (Expr item in wrapper.Items)
            {
                if (item is Expr.Variable)
                {
                    owner.Operand(XRegisterTag, 0);
                }
                else
                {
                    AttributeLiteral.TryNormalizeConstant(item, out var constant);
                    owner.LiteralOperand(constant);
                }
            }

            // A finite term cannot equal a tuple containing that same term.
            // Consequently the updated field always differs from the input.
            owner.Op(UpdateRecord, AtomTag, owner.Intern("copy"));
            owner.Operand(BeamWire.UnsignedTag, tuple.Items.Count);
            owner.EmitTypedRegister(1, TupleTypeBits);
            owner.Operand(YRegisterTag, 0);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, index + 1);
            owner.EmitTypedRegister(0, TupleTypeBits);
            owner.MoveToX0(XRegisterTag, 2);
            EmitEntryCall(new EntryCall(
                recurse,
                null,
                [],
                []
            ));
            ReturnSavedHead();
            Mark(nil);
            owner.EmitNilTest(XRegisterTag, 0, failed);
            owner.instructions.WriteByte(Return);

            return true;
        }
    }
}
