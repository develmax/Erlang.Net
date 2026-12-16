using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitRecordFoldFinish(FunctionDefinition function, bool checkOnly = false)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable initial, Value: Expr.RecordConstruction { Wildcard: null } seed },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Tuple fields] },
                            Value: Expr.Call
                            {
                                Module: null, DynamicRemote: false, Arguments: [
                                Expr.Variable source, Expr.Variable value, var empty
                            ]
                            } fold
                        },
                        Expr.Match { Pattern: Erlang.Pattern.Variable mapped, Value: Expr.Call { Arguments: [Expr.Variable key] } transform },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable second, Value: Expr.Call
                            {
                                Arguments: [
                            Expr.Variable data, Expr.Variable table, var nil
                        ]
                            } rebuild
                        },
                        Expr.Tuple { Items: [Expr.Variable result, Expr.Variable retained] }
                    ]
                    }
                }
            ] || !HasTupleTag(fields, out var tag) || seed.Definition.Name != tag.Name
                || fields.Items.Count != seed.Definition.Fields.Count + 1 || fields.Items.Count >= FirstReservedXRegister
                || !IsNilExpression(empty) || !IsNilExpression(nil) || source.Name != input.Name || value.Name != initial.Name
                || first.Name != data.Name || table.Name != mapped.Name || result.Name != second.Name
                || !TryResolveOrdinaryCallTarget(transform, out var transformModule)
                || !TryResolveOrdinaryCallTarget(rebuild, out var rebuildModule)
                || !localFunctions.TryGetValue((fold.Function, 3), out var reducer)
                || !ProvesStructuralValue(reducer, -1, new RequiredTuple(
                    2,
                    null,
                    1,
                    new RequiredTuple(fields.Items.Count, tag)
                )))
            {
                return false;
            }

            var constants = new List<Term> { tag };
            foreach (var field in seed.Definition.Fields)
            {
                var initializer = seed.Fields.FirstOrDefault(f => f.Name == field.Name)?.Value ?? field.Value;
                if (!AttributeLiteral.TryNormalizeConstant(initializer, out var constant))
                {
                    return false;
                }
                constants.Add(constant);
            }
            var used = fields.Items.Skip(1).Where(field => !IsWildcard(field) && field is not Erlang.Pattern.Any).ToArray();
            if (used is not [Erlang.Pattern.Variable selected, Erlang.Pattern.Variable saved] || key.Name != selected.Name
                || retained.Name != saved.Name || !DistinctBindings(
                    input,
                    initial,
                    first,
                    selected,
                    saved,
                    mapped,
                    second
                ))
            {
                return false;
            }
            int index = Array.IndexOf(fields.Items.ToArray(), selected);
            int last = Array.IndexOf(fields.Items.ToArray(), saved);
            if (checkOnly)
            {
                return true;
            }

            EmitFrameAllocation(1, 2, constants.Count + 1);
            EmitFrameInitialization(0, 2);
            owner.EmitTupleHeader(XRegisterTag, constants.Count, 1);
            foreach (Term constant in constants)
            {
                owner.LiteralOperand(constant);
            }
            owner.EmitConstant(Nil.Value, 2);
            EmitEntryCall(new EntryCall(
                fold,
                null,
                [],
                []
            ));
            EmitRangeProjection(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitTuplePart(0, index, 1);
            EmitRangeProjection(0, last, 0);
            owner.MoveToX0(XRegisterTag, 1);
            EmitEntryCall(new EntryCall(
                transform,
                transformModule,
                [],
                []
            ), CallLocation(fold, location));
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(Nil.Value, 2);
            owner.MoveToX0(YRegisterTag, 1);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 1);
            EmitEntryCall(new EntryCall(
                rebuild,
                rebuildModule,
                [],
                []
            ), CallLocation(transform, location));
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            owner.EmitFrameReturn(1);

            return true;
        }

        private bool TryEmitConstantFunctionFold(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.Variable callback, Erlang.Pattern.List { Items: [Erlang.Pattern.Tuple tuple], Tail: Erlang.Pattern.Variable tail }
                    ],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable transformed,
                            Value: Expr.Apply { Function: Expr.Variable callee, Arguments: [Expr.Variable argument] } apply
                        },
                        Expr.List
                        {
                            Items: [Expr.Tuple result], Tail: Expr.Call
                            {
                                Module: null, DynamicRemote: false, Arguments: [
                                Expr.Variable same, Expr.Variable rest
                            ]
                            } recurse
                        }
                    ]
                    }
                },
                { Guard: null, Patterns: [Erlang.Pattern.Variable { }, var nil], Body: var empty }
            ] || !IsEmptyListPattern(nil) || !IsNilExpression(empty) || callback.Name != callee.Name
                || same.Name != callback.Name || tail.Name != rest.Name || recurse.Function != function.Name
                || !HasTupleTag(tuple, out var tag) || tuple.Items.Count < 3 || tuple.Items.Count >= FirstReservedXRegister
                || result.Items.Count != tuple.Items.Count || result.Items[0] is not Expr.Literal { Value: Atom key } || !key.Equals(tag)
                || result.Items[^1] is not Expr.Variable output || output.Name != transformed.Name
                || tuple.Items[^1] is not Erlang.Pattern.Variable source || source.Name != argument.Name)
            {
                return false;
            }
            int width = tuple.Items.Count;
            var names = new HashSet<string>(StringComparer.Ordinal);
            if (!BindOnce(
                names,
                callback,
                tail,
                transformed,
                source
            ))
            {
                return false;
            }
            for (int i = 1; i < width - 1; ++i)
            {
                if (tuple.Items[i] is not Erlang.Pattern.Variable field || !BindOnce(names, field)
                    || result.Items[i] is not Expr.Variable copy || copy.Name != field.Name)
                {
                    return false;
                }
            }

            string? target = null;
            if (!HasOnlyLocalCalls(
                function,
                2,
                (caller, call) =>
                {
                    if (ReferenceEquals(call, recurse))
                    {
                        return true;
                    }
                    if (call.Arguments[0] is not Expr.FunctionReference { Arity: 1 } local
                        || target is not null && local.Name != target || !entries.ContainsKey((local.Name, 1)))
                    {
                        return false;
                    }
                    target = local.Name;

                    return true;
                }
            ) || target is null || !ProvesStructuralValue(function, 1, new RequiredList(new RequiredTuple(width, tag))))
            {
                return false;
            }
            var direct = new Expr.Call(null, target, apply.Arguments) { SourceLine = apply.SourceLine };
            int finish = Label();
            owner.EmitNonemptyList(1, finish);
            EmitFrameAllocation(2, 3);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                2
            );
            owner.EmitListParts(
                1,
                YRegisterTag,
                1,
                YRegisterTag,
                0
            );
            EmitSavedRecordField(1, width - 1, 0);
            EmitEntryCall(new EntryCall(
                direct,
                null,
                [],
                []
            ));
            owner.Op(Swap, YRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                XRegisterTag,
                1
            );
            EmitRangeTrim(1, 2);
            EmitEntryCall(new EntryCall(
                recurse,
                null,
                [],
                []
            ), CallLocation(direct, location));
            EmitRebuiltRow(tag, width);
            Mark(finish);
            owner.EmitConstant(Nil.Value, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private void EmitRebuiltRow(Atom tag, int width)
        {
            EmitOwnedRecordHeap(width + 1 + ConsHeapWords, 1);
            for (int i = 1; i < width - 1; i++)
            {
                EmitSavedRecordField(0, i, i);
            }
            owner.EmitTupleHeader(XRegisterTag, width, 1);
            owner.LiteralOperand(tag);
            for (int i = 1; i < width - 1; i++)
            {
                owner.Operand(XRegisterTag, i);
            }
            owner.Operand(YRegisterTag, 1);
            ReturnCons(() => owner.Operand(XRegisterTag, 1), 2);
        }

        private bool TryEmitStateRecordFold(FunctionDefinition function, bool checkOnly = false)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Tuple tuple], Tail: Erlang.Pattern.Variable tail },
                        Erlang.Pattern.Variable state, Erlang.Pattern.Variable acc
                    ],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable product, Erlang.Pattern.Variable updated] },
                            Value: Expr.Call
                            {
                                Module: null, DynamicRemote: false, Arguments: [
                                Expr.Variable field, var nil, Expr.Variable previous
                            ]
                            } step
                        },
                        Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [
                            Expr.Variable next, Expr.Variable current, Expr.List { Items: [Expr.Tuple row], Tail: Expr.Variable prior }
                        ]
                        } fold
                    ]
                    }
                },
                {
                    Guard: null, Patterns: [var empty, Erlang.Pattern.Variable final, Erlang.Pattern.Variable rows],
                    Body: Expr.Tuple { Items: [Expr.Variable left, Expr.Variable right] }
                }
            ] || !IsEmptyListPattern(empty) || !DistinctBindings(final, rows) || left.Name != rows.Name || right.Name != final.Name
                || !IsNilExpression(nil) || previous.Name != state.Name || fold.Function != function.Name
                || next.Name != tail.Name || current.Name != updated.Name || prior.Name != acc.Name
                || !HasTupleTag(tuple, out var tag) || tuple.Items.Count < 4 || tuple.Items.Count >= FirstReservedXRegister
                || row.Items.Count != tuple.Items.Count || row.Items[0] is not Expr.Literal { Value: Atom key } || !tag.Equals(key)
                || tuple.Items[^2] is not Erlang.Pattern.Variable ignored || tuple.Items[^1] is not Erlang.Pattern.Variable source
                || source.Name != field.Name || row.Items[^1] is not Expr.Variable fresh || fresh.Name != product.Name
                || row.Items[^2] is not Expr.RecordAccess { Value: Expr.Variable bound } read || bound.Name != updated.Name
                || read.Index <= 0 || read.Index >= read.Arity || !localFunctions.TryGetValue((step.Function, 3), out var reducer))
            {
                return false;
            }

            int width = tuple.Items.Count;
            var names = new HashSet<string>(StringComparer.Ordinal);
            if (!BindOnce(
                names,
                tail,
                state,
                acc,
                product,
                updated,
                source
            )
                || !IsWildcard(ignored) && !BindOnce(names, ignored))
            {
                return false;
            }
            for (int i = 1; i < width - 2; ++i)
            {
                if (tuple.Items[i] is not Erlang.Pattern.Variable variable || !BindOnce(names, variable)
                    || row.Items[i] is not Expr.Variable copy || copy.Name != variable.Name)
                {
                    return false;
                }
            }
            if (!ProvesStructuralValue(function, 0, new RequiredList(new RequiredTuple(width, tag)))
                || !ProvesStructuralValue(reducer, -1, new RequiredTuple(
                    2,
                    null,
                    1,
                    new RequiredTuple(read.Arity, Term.A(read.Name))
                )))
            {
                return false;
            }

            if (checkOnly)
            {
                return true;
            }

            int finish = Label();
            owner.EmitNonemptyList(0, finish);
            EmitFrameAllocation(3, 3);
            owner.MoveRegister(
                XRegisterTag,
                2,
                YRegisterTag,
                2
            );
            owner.EmitListParts(
                0,
                YRegisterTag,
                1,
                YRegisterTag,
                0
            );
            EmitSavedRecordField(1, width - 1, 0);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.EmitConstant(Nil.Value, 1);
            EmitEntryCall(new EntryCall(
                step,
                null,
                [],
                []
            ));
            EmitOwnedRecordHeap(width + 1 + ConsHeapWords, 1);
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitTuplePart(1, read.Index, 2);
            owner.EmitTuplePart(0, 0, 0);
            for (int i = 1; i < width - 2; ++i)
            {
                EmitSavedRecordField(1, i, i + 2);
            }
            owner.EmitTupleHeader(XRegisterTag, width);
            owner.LiteralOperand(tag);
            for (int i = 1; i < width - 2; ++i)
            {
                owner.Operand(XRegisterTag, i + 2);
            }
            owner.Operand(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Op(PutList, XRegisterTag, 0);
            owner.Operand(YRegisterTag, 2);
            owner.Operand(XRegisterTag, 2);
            owner.MoveToX0(YRegisterTag, 0);
            EmitPreparedFrameTail(new EntryCall(
                fold,
                null,
                [],
                []
            ), CallLocation(step, location), 3);
            Mark(finish);
            EmitOwnedRecordHeap(3, 3);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);

            return true;
        }
    }
}
