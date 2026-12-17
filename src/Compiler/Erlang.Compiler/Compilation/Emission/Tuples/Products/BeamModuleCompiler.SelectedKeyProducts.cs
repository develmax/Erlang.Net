using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitSelectedKeyProducts(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                { Guard: null, Patterns: [var nil], Body: var empty },
                {
                    Patterns: [Erlang.Pattern.Variable input], Guard: var list,
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [var key, var index, Expr.Variable items] } search,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                                    Erlang.Pattern.Literal { Value: Atom found },
                                    Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom expected }, Erlang.Pattern.Variable value] }
                                ]
                            }],
                            Body: Expr.Case
                            {
                                Value: Expr.Call { Arguments: [var removed, var column, Expr.Variable original] } delete,
                                Clauses: [
                                { Guard: null, Patterns: [var none], Body: var only },
                                { Guard: null, Patterns: [Erlang.Pattern.Variable rest], Body: var both }
                                    ]
                            }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom missing }],
                            Body: Expr.RecordConstruction { Wildcard: null } untouched
                        }
                        ]
                    } selection
                },
                { Guard: null, Patterns: [Erlang.Pattern.Variable], Body: var other }
                ]
                || !DistinctBindings(input, value, rest) || items.Name != input.Name || original.Name != input.Name
                || !IsEmptyListPattern(nil) || !IsEmptyListPattern(none) || !IsUnaryBif(list, AutoImportNames.IsList, input)
                || !BindActionCall(ref search) || !BindActionCall(ref delete)
                || !TryFoldSourceConstant(key, out var firstKey) || !TryFoldSourceConstant(index, out var firstIndex)
                || !TryFoldSourceConstant(removed, out var secondKey) || !TryFoldSourceConstant(column, out var secondIndex)
                || !TryFoldSourceConstant(ExpandStackRecords(empty), out var fallback)
                || !TryFoldSourceConstant(ExpandStackRecords(other), out var additional) || !fallback.Equals(additional)
                || RecordExpressions.Create(untouched).Items is not [Expr.Literal tag, Expr.Variable passed, var constant]
                || passed.Name != input.Name || !TryFoldSourceConstant(constant, out var last))
            {
                return false;
            }

            var property = new Dictionary<string, int>(StringComparer.Ordinal) { [value.Name] = 1 };
            var complete = new Dictionary<string, int>(property, StringComparer.Ordinal) { [rest.Name] = 0 };
            if (ReadFieldConstruction(only, property) is not { } single || ReadFieldConstruction(both, complete) is not { } pair)
            {
                return false;
            }

            int multiple = Label();
            int absent = Label();
            int defaults = Label();
            int invalid = Label();
            EmitColumnComparison(
                0,
                Nil.Value,
                defaults,
                ExactNotEqualTest
            );
            owner.EmitNonemptyList(0, defaults);
            EmitFrameAllocation(1, 2);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(0, 1);
            owner.EmitConstant(firstIndex, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            owner.EmitConstant(firstKey, 0);
            var at = EmitBranchCall(search, location);
            EmitProjectionTest(IsTuple, 0, absent);
            owner.Op(IsTaggedTuple, LabelTag, invalid);
            owner.EmitTypedRegister(0, TupleTypeBits);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.LiteralOperand(found);
            owner.Op(GetTupleElement, XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(YRegisterTag, 0);
            owner.Op(IsTaggedTuple, LabelTag, invalid);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.LiteralOperand(expected);
            owner.EmitConstant(secondIndex, 1);
            ReloadOutgoingY(1, 2);
            owner.InitStackSlot(1);
            owner.EmitConstant(secondKey, 0);
            EmitBranchCall(delete, at);
            EmitSavedTuplePart(
                0,
                1,
                XRegisterTag,
                1
            );
            EmitProjectionTest(IsNil, 0, multiple);
            Construct(single);
            Mark(multiple);
            Construct(pair);
            Mark(absent);
            EmitColumnComparison(0, missing, invalid);
            EmitOwnedRecordHeap(4, 0);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(tag.Value);
            owner.Operand(YRegisterTag, 1);
            owner.LiteralOperand(last);
            owner.EmitFrameReturn(2);
            Mark(defaults);
            owner.EmitLiteralReturn(fallback);
            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(selection));

            return true;

            void Construct(FieldConstruction product)
            {
                EmitOwnedRecordHeap(product.Width + 1, 2);
                product.Emit(new Dictionary<int, int> { [0] = 0, [1] = 1 });
                owner.EmitFrameReturn(2);
            }
        }

        private bool TryEmitRetainedConsProducts(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable single], Tail: null }, Erlang.Pattern.Variable first
                    ], Body: var one
                },
                { Guard: null, Patterns: [AliasPattern alias, Erlang.Pattern.Variable second], Body: var many }
                ]
                || !TryReadPatternAlias(alias, out var original, out var shape)
                || shape is not Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: var tail }
                || tail is null || !IsWildcard(tail) || !DistinctBindings(single, first) || !DistinctBindings(head, original, second))
            {
                return false;
            }

            var left = new Dictionary<string, int>(StringComparer.Ordinal) { [single.Name] = 2, [first.Name] = 1 };
            var right = new Dictionary<string, int>(StringComparer.Ordinal) { [head.Name] = 2, [second.Name] = 1, [original.Name] = 0 };
            if (ReadFieldConstruction(one, left) is not { Reads.Length: 2 } exact
                || ReadFieldConstruction(many, right) is not { Reads.Length: 3 } general)
            {
                return false;
            }

            int more = Label();
            EmitProjectList(
                0,
                2,
                3,
                failure
            );
            EmitProjectionTest(IsNil, 3, more);
            var registers = new Dictionary<int, int> { [0] = 0, [1] = 1, [2] = 2 };
            EmitOwnedRecordHeap(exact.Width + 1, 3);
            exact.Emit(registers);
            owner.instructions.WriteByte(Return);
            Mark(more);
            EmitOwnedRecordHeap(general.Width + 1, 3);
            general.Emit(registers);
            owner.instructions.WriteByte(Return);

            return true;
        }
    }
}
