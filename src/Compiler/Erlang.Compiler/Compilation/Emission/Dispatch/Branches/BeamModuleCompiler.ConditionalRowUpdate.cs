using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool ReturnsAccumulatorPair(Expr.Call call)
        {
            if (call is not { DynamicRemote: false, Module: null, Arguments.Count: 1 }
                || !localFunctions.TryGetValue((call.Function, 1), out var function)
                || owner.IsDeclaredNative((call.Function, 1)) || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable input],
                        Body: Expr.Call
                        {
                            Function: ListModuleNames.FoldLeft or ListModuleNames.FoldRight,
                            Arguments: [Expr.Fun { SelfName: null } fold, var initial, Expr.Variable list]
                        } apply
                    }]
                || !TryResolveOrdinaryCallTarget(apply, out var module) || module != ListModuleNames.Module
                || input.Name != list.Name || IsWildcard(input) || !HasClosureInputs(fold, [input])
                || ReadPairedOptions(fold.Clauses) is null)
                return false;

            return ReadFoldTuple(initial) is { Items.Count: 2 }
                || initial is Expr.Literal { Value: TupleTerm { Items.Count: 2 } };
        }

        private bool ReturnsMappedList(Expr.Call call)
        {
            if (call is not { Module: null, DynamicRemote: false, Arguments.Count: 2 }
                || !localFunctions.TryGetValue((call.Function, 2), out var function) || owner.IsDeclaredNative((function.Name, 2))
                || ReadCallbackPipeline(function) is not { } flow || !localFunctions.TryGetValue((flow.Project.Function, 1), out var helper)
                || owner.IsDeclaredNative((helper.Name, 1)))
                return false;

            return helper.IsRecursiveListMapper && helper.RecursiveGenerator is
            {
                Items: [Expr.Variable], Qualifiers: [ComprehensionQualifier.Generator { Strict: true, Pattern: Erlang.Pattern.Tuple }]
            };
        }

        // A fold may skip the reducer entirely. Prove the initial record
        // and every successful step before removing the match on its result.
        private bool ProducesRecord(Expr.Call call, string tag, int size)
        {
            if (!HasOrdinaryClosedTryTarget(call))
            {
                return false;
            }

            var producer = localFunctions[(call.Function, call.Arguments.Count)];
            if (HasProvenRecordInput(
                producer,
                -1,
                tag,
                size
            ))
            {
                return true;
            }

            return producer.Clauses is [
                {
                    Patterns: [_, AliasPattern alias],
                    Body: Expr.Call
                    {
                        Module: ListModuleNames.Module, Function: ListModuleNames.FoldLeft or ListModuleNames.FoldRight,
                        DynamicRemote: false,
                        Arguments: [Expr.FunctionReference { Arity: 2 } step, Expr.Variable initial, _]
                    }
                }]
                && ReadEventState(alias, out var seed, out var fields) && seed.Name == initial.Name
                && fields.Count == size && fields[0] is Erlang.Pattern.Literal { Value: Atom name } && name.Name == tag
                && localFunctions.TryGetValue((step.Name, 2), out var reducer)
                && HasProvenRecordInput(
                    reducer,
                    -1,
                    tag,
                    size
                );
        }

        private bool TryEmitGuardedRecordReply(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second,
                            Erlang.Pattern.Variable third, Erlang.Pattern.Variable last],
                        Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match
                            {
                                Pattern: Erlang.Pattern.Tuple pattern,
                                Value: Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Variable carrier,
                                    Value: Expr.Call { Arguments: [Expr.Variable source, Expr.RecordConstruction { Wildcard: null } seed] } produce
                                }
                            },
                            Expr.Case
                            {
                                Value: Expr.Call { Arguments: [Expr.Variable lookup, Expr.Variable a, Expr.Variable b] } query,
                                Clauses: [
                                {
                                    Patterns: [AliasPattern alias],
                                    Guard: Expr.RecordAccess { Value: Expr.Variable positive } flag,
                                    Body: Expr.Sequence { Items: [Expr.Call effect, Expr.Variable kept] }
                                },
                                {
                                    Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [
                                            Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable payload]
                                    }],
                                    Guard: Expr.Unary
                                    {
                                        Operator: ErlangOperators.Not,
                                        Operand: Expr.RecordAccess { Value: Expr.Variable negative } opposite
                                    },
                                    Body: Expr.Tuple { Items: [var outer, Expr.Tuple { Items: [var inner, Expr.Variable item] }] }
                                },
                                {
                                    Patterns: [Erlang.Pattern.Literal { Value: Atom fallback }], Guard: null,
                                    Body: Expr.Call { Arguments: [Expr.Variable forwarded] } tail
                                }]
                            }]
                        }
                    }]
                || !DistinctBindings(
                    first,
                    second,
                    third,
                    last,
                    carrier
                )
                || source.Name != last.Name || a.Name != first.Name || b.Name != third.Name
                || positive.Name != carrier.Name || negative.Name != carrier.Name || forwarded.Name != carrier.Name
                || flag.Index != opposite.Index || flag.Name != opposite.Name || flag.Arity != opposite.Arity
                || flag.Arity != pattern.Items.Count || flag.Index < 1 || flag.Index >= flag.Arity
                || !TryResolveOrdinaryCallTarget(query, out var target) || target is null or ErlangModuleNames.Module
                || !HasOrdinaryClosedTryTarget(tail) || !TryResolveOrdinaryCallTarget(effect, out _)
                || ReadConstantArguments(effect.Arguments) is not { Length: > 0 } constants || constants.Length >= FirstReservedXRegister
                || !TryFoldSourceConstant(outer, out var wrapper) || !TryFoldSourceConstant(inner, out var reason)
                || !ProducesRecord(produce, flag.Name, flag.Arity))
            {
                return false;
            }

            string[] names = [first.Name, second.Name, third.Name, last.Name];
            var bound = new HashSet<string>(names, StringComparer.Ordinal) { carrier.Name };
            if (ReadFreshRecordFields(pattern, bound, out var record) is not { Count: 1 } fields
                || record.Name != flag.Name || !fields.TryGetValue(lookup.Name, out int column)
                || !bound.Add(lookup.Name) || IsWildcard(payload) || bound.Contains(payload.Name) || item.Name != payload.Name
                || !ReadEventState(alias, out var reply, out var parts) || !bound.Add(reply.Name) || IsWildcard(reply)
                || kept.Name != reply.Name || parts is not [Erlang.Pattern.Literal { Value: Atom success }, Erlang.Pattern.Variable unused]
                || !tag.Equals(success) || bound.Contains(unused.Name))
            {
                return false;
            }

            var elements = RecordExpressions.Create(seed).Items;
            var inputs = new List<(int Register, Term? Constant)>();
            foreach (var element in elements)
            {
                int x = element is Expr.Variable value ? Array.IndexOf(names, value.Name) : -1;
                if (x >= 0)
                {
                    inputs.Add((x, null));
                }
                else if (TryFoldSourceConstant(element, out var literal))
                {
                    inputs.Add((-1, literal));
                }
                else
                {
                    return false;
                }
            }

            // The two arguments live through the constructor. Each dies as
            // the query is prepared, freeing slots for the record and result.
            EmitFrameAllocation(function.Arity, 2, elements.Count + 1);
            SaveOutgoingX(2, 0);
            SaveOutgoingX(0, 1);
            owner.EmitTupleHeader(XRegisterTag, elements.Count, 1);
            foreach (var input in inputs)
            {
                if (input.Constant is { } literal)
                {
                    owner.LiteralOperand(literal);
                }
                else
                {
                    owner.Operand(XRegisterTag, input.Register);
                }
            }

            owner.MoveToX0(XRegisterTag, 3);
            var at = EmitBranchCall(produce, location);
            owner.EmitTuplePart(0, column, 1);
            ReloadOutgoingY(1, 3);
            SaveOutgoingX(0, 1);
            ReloadOutgoingY(0, 2);
            owner.MoveToX0(XRegisterTag, 1);
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                1
            );
            EmitFrameInitialization(0, 1);
            at = EmitBranchCall(query, at);
            SaveOutgoingX(0, 0);

            int yes = Label();
            int no = Label();
            int scalar = Label();
            int fail = Label();
            owner.Op(IsTuple, LabelTag, scalar);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsTaggedTuple, LabelTag, fail);
            owner.EmitTypedRegister(0, TupleTypeBits);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.LiteralOperand(tag);
            owner.EmitTuplePart(
                1,
                flag.Index,
                0,
                YRegisterTag
            );
            owner.EmitAtomSelection(
                0,
                fail,
                ErlangBooleanAtoms.False,
                no,
                ErlangBooleanAtoms.True,
                yes
            );

            Mark(yes);
            for (int i = 1; i < constants.Length; i++)
            {
                owner.EmitConstant(constants[i], i);
            }

            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 1);
            owner.EmitConstant(constants[0], 0);
            EmitBranchCall(effect, at);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);

            Mark(no);
            EmitOwnedRecordHeap(6, 0);
            owner.EmitTuplePart(
                0,
                1,
                0,
                YRegisterTag
            );
            EmitCallbackPair(reason);
            EmitCallbackPair(wrapper);
            owner.EmitFrameReturn(2);

            Mark(scalar);
            owner.EmitAtomTest(0, fallback.Name, fail);
            ReloadOutgoingY(1, 0);
            EmitTailLocal(owner.LocalCallTarget(tail.Function, 1, entries[(tail.Function, 1)]), 1, 2);

            Mark(fail);
            owner.EmitLine(at);
            owner.Op(CaseEnd, YRegisterTag, 0);

            return true;
        }

        private bool TryEmitSelectedUpdates(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            return TryEmitGuardedFieldReplacement(function) || TryEmitNestedMappedUpdate(function, failure);
        }

        private bool TryEmitGuardedFieldReplacement(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [AliasPattern alias], Guard: var guard, Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable argument] } lookup,
                        Clauses: [
                        { Patterns: [Erlang.Pattern.Literal { Value: Atom unchanged }], Guard: null, Body: Expr.Variable original },
                        {
                            Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable payload] }],
                            Guard: var check, Body: Expr.RecordUpdate
                            {
                                Value: Expr.Variable source,
                                Fields: [{ Index: var index, Value: Expr.Variable value }]
                            } update
                        }
                        ]
                    }
                },
                { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Variable identity }
                ]
                || !TryReadPatternAlias(alias, out var binding, out var pattern) || pattern is not Erlang.Pattern.Tuple row
                || !HasTupleTag(row, out var name) || name.Name != update.Name || row.Items.Count != update.Arity
                || binding.Name != source.Name || binding.Name != original.Name || !DistinctBindings(binding, payload)
                || !IsEmptyListPattern(row.Items[index]) || IsWildcard(other) || other.Name != identity.Name
                || payload.Name != value.Name || !IsUnaryBif(check, AutoImportNames.IsAtom, payload)
                || !TryResolveOrdinaryCallTarget(lookup, out var module))
            {
                return false;
            }

            int key = 0;
            for (int i = 1; i < row.Items.Count; i++)
            {
                if (i == index || IsEffectWildcard(row.Items[i]))
                {
                    continue;
                }

                if (key != 0 || i < index || row.Items[i] is not Erlang.Pattern.Variable parameter
                    || !DistinctBindings(binding, parameter, payload) || parameter.Name != argument.Name
                    || !IsUnaryBif(guard, AutoImportNames.IsAtom, parameter))
                {
                    return false;
                }

                key = i;
            }

            if (key == 0)
            {
                return false;
            }

            int scalar = Label();
            int fallback = Label();
            int reject = Label();
            owner.EmitRecordTest(
                fallback,
                XRegisterTag,
                0,
                name,
                row.Items.Count
            );
            owner.EmitTuplePart(0, index, 1);
            owner.EmitNilTest(XRegisterTag, 1, fallback);
            owner.EmitTuplePart(0, key, 1);
            owner.Op(IsAtom, LabelTag, fallback);
            owner.Operand(XRegisterTag, 1);
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(0, 0);
            owner.MoveToX0(XRegisterTag, 1);
            EmitBranchCall(lookup with { Module = module }, location);

            // Keep the selector intact for case_end. Only a successful tag
            // and guard let the projected field escape the match.
            owner.Op(IsTuple, LabelTag, scalar);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsTaggedTuple, LabelTag, reject);
            owner.EmitTypedRegister(0, TupleTypeBits);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.LiteralOperand(tag);
            owner.EmitTuplePart(0, 1, 1);
            owner.Op(IsAtom, LabelTag, reject);
            owner.Operand(XRegisterTag, 1);
            EmitOwnedRecordHeap(update.Arity + 1, 2);

            // The old field is nil and the new field is an atom. Since their
            // types are disjoint the identity test of a reuse update is dead.
            EmitOwnedRecordUpdate(
                update.Arity,
                YRegisterTag,
                0,
                0,
                [(index, XRegisterTag, 1, null)],
                operandType: AtomTypeBits,
                forceCopy: true
            );
            owner.EmitFrameReturn(1);
            Mark(scalar);
            owner.EmitAtomTest(0, unchanged.Name, reject);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);
            Mark(fallback);
            owner.instructions.WriteByte(Return);
            Mark(reject);
            owner.Op(CaseEnd, XRegisterTag, 0);

            return true;
        }

        private bool TryEmitNestedMappedUpdate(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [var pattern, Erlang.Pattern.Variable list, Erlang.Pattern.Variable context],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable bound, Value: Expr.Fun { SelfName: null } closure },
                        Expr.RecordUpdate
                        {
                            Value: Expr.Variable root, Fields: [
                                {
                                    Index: var outerField, Value: Expr.RecordUpdate
                                    {
                                        Value: Expr.Variable parent, Fields: [
                                            {
                                                Index: var innerField, Value: Expr.Call
                                                {
                                                    Function: ListModuleNames.ZipWith,
                                                    Arguments: [Expr.Variable callback, Expr.Variable rows, Expr.Variable other]
                                                } call
                                            }
                            ]
                                    } inner
                                }
                        ]
                        } outer
                    ]
                    }
                }
                ]
                || ReadSelectedRecordAlias(pattern, outer.Name, outer.Arity) is not { } first
                || ReadSelectedRecordAlias(first.Item, inner.Name, inner.Arity) is not { Item: Erlang.Pattern.Variable data } second
                || first.State.Name != root.Name || first.Field != outerField || second.State.Name != parent.Name
                || second.Field != innerField || data.Name != rows.Name || list.Name != other.Name || callback.Name != bound.Name
                || !DistinctBindings(
                    first.State,
                    second.State,
                    data,
                    list,
                    context,
                    bound
                )
                || !HasClosureInputs(closure, [first.State, second.State, data, list, context], context)
                || !TryResolveOrdinaryCallTarget(call, out var module) || module != ListModuleNames.Module)
            {
                return false;
            }

            // Only the two original records survive the call. The capture
            // dies in make_fun3, so its register becomes the argument scratch.
            int scratch = function.Arity;
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                0,
                Term.A(outer.Name),
                outer.Arity
            );
            owner.EmitTuplePart(0, outerField, scratch);
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                scratch,
                Term.A(inner.Name),
                inner.Arity
            );
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 2);
            owner.EmitClosureHeap(1, scratch + 1, 1);
            SaveOutgoingX(scratch, 0);
            SaveOutgoingX(0, 1);
            EmitGeneralClosure(closure, heapChecked: true, captureRegisters: new Dictionary<string, int> { [context.Name] = 2 });
            owner.EmitTuplePart(scratch, innerField, 2);
            owner.Op(Swap, XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            EmitBranchCall(call with { Module = module }, location);
            EmitOwnedRecordHeap(inner.Arity + 1 + outer.Arity + 1, 1);
            EmitOwnedRecordUpdate(
                inner.Arity,
                YRegisterTag,
                0,
                0,
                [(innerField, XRegisterTag, 0, null)],
                operandType: ProperListTypeBits
            );
            EmitOwnedRecordUpdate(
                outer.Arity,
                YRegisterTag,
                1,
                0,
                [(outerField, XRegisterTag, 0, null)],
                operandType: TupleTypeBits
            );
            owner.EmitFrameReturn(2);

            return true;
        }

        private bool TryEmitConditionalRowUpdate(FunctionDefinition function, int failure)
        {
            if (TryEmitSelectedUpdates(function, failure))
            {
                return true;
            }

            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [var pattern, Erlang.Pattern.Variable input],
                    Body: Expr.Case
                    {
                        Value: Expr.Call options, Clauses: [
                        {
                            Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable threshold, Erlang.Pattern.Variable list] }],
                            Guard: Expr.GuardAlternatives
                            {
                                Items: [
                                    Expr.Binary
                                {
                                    Operator: ErlangOperators.AndAlso, Left: var type, Right: Expr.Binary
                                    { Operator: ErlangOperators.Greater, Left: Expr.Variable measured, Right: Expr.Literal { Value: Integer lower } }
                                },
                                    Expr.Binary { Operator: ErlangOperators.ExactNotEqual, Left: Expr.Variable tested, Right: var empty }]
                            },
                            Body: Expr.Sequence
                            {
                                Items: [
                                    Expr.Case { Value: Expr.Call { Arguments: [var option, Expr.Variable source] } enabled } branch,
                                    Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Variable mapped, Value: Expr.Call
                                    { Arguments: [Expr.Variable items, var configuration] } transform
                                },
                                    Expr.Tuple
                                {
                                    Items: [Expr.Literal { Value: Atom success }, Expr.RecordUpdate
                                    { Value: Expr.Variable changed, Fields: [{ Index: var index, Value: Expr.Variable output }] } update]
                                }]
                            }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Variable ignored],
                            Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom same }, Expr.Variable preserved] }
                        }]
                    }
                }]
                || ReadEventRecord(pattern) is not { Alias: { } original, Fields.Count: 2 } row
                || !DistinctBindings([input, original, threshold, list, mapped, .. row.Fields.Keys.Select(k => new Erlang.Pattern.Variable(k))])
                || ignored.Name == input.Name || ignored.Name == original.Name || row.Fields.ContainsKey(ignored.Name)
                || !MatchesVariables(options.Arguments, input) || !ReturnsAccumulatorPair(options)
                || !IsUnaryEntryTest(type, AutoImportNames.IsInteger, threshold) || threshold.Name != measured.Name
                || list.Name != tested.Name || !TryFoldSourceConstant(empty, out var nil) || nil is not Nil
                || !TryFoldSourceConstant(option, out var key) || input.Name != source.Name || !TryResolveOrdinaryCallTarget(enabled, out _)
                || !ReadBooleanBranches(branch, out var yes, out var no) || !TryFoldSourceConstant(no, out _)
                || yes is not Expr.Call { Arguments: [var template, Expr.List { Tail: null } arguments] } log
                || !TryFoldSourceConstant(template, out var text) || !MatchesVariables(arguments.Items, threshold, list)
                || !TryResolveOrdinaryCallTarget(log, out _) || !row.Fields.TryGetValue(items.Name, out int data)
                || ReadFoldTuple(configuration) is not
                {
                    Items: [Expr.Literal { Value: Atom tag }, Expr.Variable prefix,
                    Expr.Variable x, Expr.Variable y]
                } || !row.Fields.TryGetValue(prefix.Name, out int field)
                || x.Name != threshold.Name || y.Name != list.Name || !ReturnsMappedList(transform)
                || !success.Equals(same) || preserved.Name != original.Name || changed.Name != original.Name
                || row.Tag.Name != update.Name || row.Count != update.Arity || mapped.Name != output.Name)
                return false;

            int alternative = Label();
            int take = Label();
            int positive = Label();
            int negative = Label();
            int unknown = Label();
            EmitDetailRecordTest(
                0,
                row.Count,
                row.Tag,
                failure
            );
            EmitFrameAllocation(2, 4);
            EmitFrameInitialization(0, 2);
            SaveOutgoingX(1, 2);
            SaveOutgoingX(0, 3);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            var at = EmitBranchCall(options, location);
            SaveRequestField(0, 0, 1);
            SaveRequestField(0, 1, 0);
            owner.Op(IsInteger, LabelTag, alternative);
            owner.Operand(YRegisterTag, 1);
            owner.Op(IsGreaterOrEqual, LabelTag, take);
            owner.LiteralOperand(lower);
            owner.EmitTypedRegister(1, IntegerTypeBits, registerTag: YRegisterTag);
            Mark(alternative);
            owner.Op(IsNil, LabelTag, take);
            owner.Operand(YRegisterTag, 0);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(same.Name)), (YRegisterTag, 3));
            owner.EmitFrameReturn(4);

            Mark(take);
            ReloadOutgoingY(2, 1);
            EmitFrameInitialization(2, 3);
            owner.EmitConstant(key, 0);
            at = EmitBranchCall(enabled, at);
            EmitBooleanSelector(positive, negative, unknown);
            EmitOwnedRecordHeap(2 * ConsHeapWords, 0);
            EmitFormatCons(
                YRegisterTag,
                0,
                null,
                0,
                0
            );
            EmitFormatCons(
                YRegisterTag,
                1,
                XRegisterTag,
                0,
                1
            );
            owner.EmitConstant(text, 0);
            var logged = EmitBranchCall(log, at);
            Mark(negative);
            EmitOwnedRecordHeap(5, 0);
            owner.EmitTuplePart(
                3,
                field,
                0,
                YRegisterTag
            );
            owner.EmitTagMatchTuple(
                1,
                (AtomTag, owner.Intern(tag.Name)),
                (XRegisterTag, 0),
                (YRegisterTag, 1),
                (YRegisterTag, 0)
            );
            owner.EmitTuplePart(
                3,
                data,
                0,
                YRegisterTag
            );
            EmitRangeTrim(3, 1);
            EmitBranchCall(transform, logged);
            EmitOwnedRecordHeap(row.Count + 1 + 3, 1);
            EmitStackRecordUpdate(
                row.Count,
                0,
                true,
                (index, XRegisterTag, 0, ProperListTypeBits)
            );
            EmitWrappingPair(success, 0);
            owner.EmitFrameReturn(1);
            Mark(unknown);
            owner.EmitLine(at);
            owner.Op(CaseEnd, XRegisterTag, 0);

            return true;
        }
    }
}
