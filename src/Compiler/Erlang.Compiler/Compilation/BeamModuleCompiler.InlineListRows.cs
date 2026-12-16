using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {

        private bool TryEmitInlineListRows(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Tuple tuple], Tail: Erlang.Pattern.Variable tail }
                    ],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable transformed,
                            Value: Expr.Case
                            {
                                Value: Expr.Tuple { Items: [Expr.Variable argument] },
                                Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [
                                            Erlang.Pattern.List
                                        {
                                            Items: [Erlang.Pattern.Tuple
                                            {
                                                Items: [
                                                Erlang.Pattern.Literal { Value: Atom mark }, Erlang.Pattern.Variable item
                                            ]
                                            }], Tail: Erlang.Pattern.Variable rest
                                        }
                                        ]
                                    }],
                                    Body: Expr.Call { Arguments: [Expr.Variable data, Expr.Variable next, var initial] } step
                                },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [
                                            Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable remaining }
                                        ]
                                    }],
                                    Body: Expr.List { Items: [Expr.Variable value], Tail: Expr.Call { Arguments: [Expr.Variable input] } loop }
                                },
                                { Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [var end] }], Body: var nil },
                                {
                                    Guard: null, Patterns: [var any], Body: Expr.Call
                                    {
                                        Module: null, DynamicRemote: false,
                                        Arguments: [Expr.Variable rejected]
                                    } failure
                                }
                                ]
                            }
                        },
                        Expr.List
                        {
                            Items: [Expr.Tuple result], Tail: Expr.Call
                            {
                                Module: null, DynamicRemote: false,
                                Arguments: [Expr.Variable untouched]
                            } recurse
                        }
                    ]
                    }
                },
                { Guard: null, Patterns: [var done], Body: var empty }
            ] || !IsEmptyListPattern(done) || !IsNilExpression(empty) || !IsEmptyListPattern(end) || !IsNilExpression(nil)
                || !IsEffectWildcard(any) || !IsNilExpression(initial) || data.Name != item.Name || next.Name != rest.Name
                || value.Name != head.Name || input.Name != remaining.Name || rejected.Name != argument.Name
                || tail.Name != untouched.Name || recurse.Function != function.Name
                || !HasTupleTag(tuple, out var tag) || tuple.Items.Count < 3 || tuple.Items.Count >= FirstReservedXRegister
                || result.Items.Count != tuple.Items.Count || result.Items[0] is not Expr.Literal { Value: Atom key } || !key.Equals(tag)
                || result.Items[^1] is not Expr.Variable output || output.Name != transformed.Name
                || tuple.Items[^1] is not Erlang.Pattern.Variable source || source.Name != argument.Name
                || !TryResolveOrdinaryCallTarget(step, out var first) || !TryResolveOrdinaryCallTarget(loop, out var second)
                || !localFunctions.TryGetValue((failure.Function, 1), out var stub) || !stub.IsInlineFailure)
            {
                return false;
            }

            int width = tuple.Items.Count;
            var names = new HashSet<string>(StringComparer.Ordinal);
            if (!BindOnce(
                names,
                tail,
                transformed,
                source,
                item,
                rest,
                head,
                remaining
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

            int info = owner.nextLabel - 2;
            int fallback = Label();
            int finish = Label();
            int join = Label();
            int reject = Label();
            int complete = Label();
            owner.EmitNonemptyList(0, complete);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.EmitRecordTest(
                info,
                XRegisterTag,
                1,
                tag,
                width
            );
            EmitGeneralFrame(3, 2, 3);
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                1
            );
            owner.MoveRegister(
                XRegisterTag,
                2,
                YRegisterTag,
                2
            );
            owner.EmitTuplePart(1, width - 1, 0);
            owner.EmitNonemptyList(0, finish);
            owner.EmitListParts(
                0,
                YRegisterTag,
                0,
                XRegisterTag,
                0
            );
            owner.EmitRecordTest(
                fallback,
                YRegisterTag,
                0,
                mark,
                2
            );
            EmitSavedRecordField(0, 1, 1);
            owner.EmitConstant(Nil.Value, 2);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitFrameInitialization(0, 1);
            EmitEntryCall(new EntryCall(
                step,
                first,
                [],
                []
            ));
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            JumpTo(join);
            Mark(fallback);
            EmitEntryCall(new EntryCall(
                loop,
                second,
                [],
                []
            ));
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            JumpTo(join);
            Mark(finish);
            owner.EmitNilTest(XRegisterTag, 0, reject);
            owner.EmitConstant(Nil.Value, 0, YRegisterTag);
            Mark(join);
            owner.MoveToX0(YRegisterTag, 2);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                2
            );
            EmitRangeTrim(1, 2);
            EmitEntryCall(new EntryCall(
                recurse,
                null,
                [],
                []
            ));
            EmitRebuiltRow(tag, width);
            Mark(reject);
            EmitPreparedFrameTail(new EntryCall(
                failure,
                null,
                [],
                []
            ), location, 3);
            Mark(complete);
            owner.EmitNilTest(XRegisterTag, 0, info);
            owner.instructions.WriteByte(Return);

            return true;
        }


        private bool TryEmitAppendChunks(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple
                        {
                            Items: [
                            Erlang.Pattern.Literal { Value: Atom tag },
                            Erlang.Pattern.List { Items: [Erlang.Pattern.Variable one], Tail: null },
                            Erlang.Pattern.Variable values, Erlang.Pattern.Tuple nested
                        ]
                        }], Tail: Erlang.Pattern.Variable tail
                    },
                        Erlang.Pattern.Variable second, Erlang.Pattern.Variable acc
                    ],
                    Body: Expr.Binary
                    {
                        Operator: ErlangOperators.Append, Left: Expr.Case build,
                        Right: Expr.List
                        {
                            Items: [Expr.Tuple row], Tail: Expr.Call
                            {
                                Module: null, DynamicRemote: false,
                                Arguments: [Expr.Variable rest, Expr.Variable unchanged, var reset]
                            } recur
                        }
                    } append
                },
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable item], Tail: Erlang.Pattern.Variable after },
                        Erlang.Pattern.Variable fixedArg, Erlang.Pattern.Variable collected
                    ],
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [
                        Expr.Variable next, Expr.Variable fixedValue, Expr.List { Items: [Expr.Variable head], Tail: Expr.Variable prior }
                    ]
                    } skip
                },
                {
                    Guard: null, Patterns: [var nil, Erlang.Pattern.Variable input, Erlang.Pattern.Variable state],
                    Body: Expr.Binary
                    {
                        Operator: ErlangOperators.Append, Left: Expr.Case final,
                        Right: Expr.Call { Arguments: [Expr.Variable source] } finish
                    } last
                }
            ] || !DistinctBindings(
                item,
                after,
                fixedArg,
                collected
            ) || next.Name != after.Name || fixedArg.Name != fixedValue.Name
                || head.Name != item.Name || prior.Name != collected.Name || recur.Function != function.Name || skip.Function != function.Name
                || !IsEmptyListPattern(nil) || !IsNilExpression(reset) || !DistinctBindings(input, state) || input.Name != source.Name
                || !TryResolveOrdinaryCallTarget(finish, out var module) || rest.Name != tail.Name || unchanged.Name != second.Name
                || !HasTupleTag(nested, out var atom) || nested.Items.Count < 2 || nested.Items.Count + 2 >= FirstReservedXRegister
                || row.Items.Count != nested.Items.Count + 2 || row.Items[0] is not Expr.Literal { Value: Atom label } || !label.Equals(atom)
                || row.Items[^2] is not Expr.Variable selected || one.Name != selected.Name
                || row.Items[^1] is not Expr.Tuple { Items: [Expr.Literal { Value: Atom wrapper }, Expr.Variable data] }
                || data.Name != values.Name || append.SourceLine <= 0 || last.SourceLine <= 0)
            {
                return false;
            }

            int width = nested.Items.Count;
            var names = new HashSet<string>(StringComparer.Ordinal);
            if (!BindOnce(
                names,
                tail,
                one,
                values,
                second,
                acc
            ))
            {
                return false;
            }
            for (int i = 1; i < width; ++i)
            {
                if (nested.Items[i] is not Erlang.Pattern.Variable field || !BindOnce(names, field)
                    || row.Items[i] is not Expr.Variable copy || field.Name != copy.Name)
                {
                    return false;
                }
            }
            if (!ProvesStructuralValue(function, 2, new RequiredList())
                || ReadChunk(build, acc, names) is not { } prefix || ReadChunk(final, state, [input.Name, state.Name]) is not { } suffix)
            {
                return false;
            }
            int info = owner.nextLabel - 2;
            int skipPrefix = Label();
            int joined = Label();
            int fallback = Label();
            int complete = Label();
            int skipSuffix = Label();
            int ended = Label();
            owner.EmitNonemptyList(0, complete);
            owner.EmitListParts(
                0,
                XRegisterTag,
                3,
                XRegisterTag,
                0
            );
            owner.EmitRecordTest(
                fallback,
                XRegisterTag,
                3,
                tag,
                4
            );
            owner.EmitTuplePart(3, 1, 4);
            owner.frameEntryTupleReads.Add((info + 1, 3, 2, 5));
            owner.EmitTuplePart(3, 2, 5);
            owner.EmitNonemptyList(4, fallback);
            owner.EmitListParts(
                4,
                XRegisterTag,
                6,
                XRegisterTag,
                4
            );
            owner.EmitNilTest(XRegisterTag, 4, fallback);
            owner.EmitTuplePart(3, 3, 4);
            owner.EmitRecordTest(
                fallback,
                XRegisterTag,
                4,
                atom,
                width
            );
            EmitGeneralFrame(7, 5, 6);
            owner.MoveRegister(
                XRegisterTag,
                6,
                YRegisterTag,
                1
            );
            owner.MoveRegister(
                XRegisterTag,
                5,
                YRegisterTag,
                2
            );
            owner.MoveRegister(
                XRegisterTag,
                4,
                YRegisterTag,
                3
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                4
            );
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                5
            );
            prefix(skipPrefix, joined);
            owner.MoveRegister(
                YRegisterTag,
                5,
                XRegisterTag,
                1
            );
            owner.EmitConstant(Nil.Value, 2);
            owner.MoveToX0(YRegisterTag, 4);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                5
            );
            owner.MoveRegister(
                YRegisterTag,
                1,
                YRegisterTag,
                4
            );
            EmitRangeTrim(2, 4);
            EmitEntryCall(new EntryCall(
                recur,
                null,
                [],
                []
            ));
            EmitOwnedRecordHeap(width + 3 + 3 + ConsHeapWords, 1);
            for (int i = 1; i < width; ++i)
            {
                EmitSavedRecordField(1, i, i);
            }
            owner.EmitTupleHeader(XRegisterTag, 2, width);
            owner.LiteralOperand(wrapper);
            owner.Operand(YRegisterTag, 0);
            owner.EmitTupleHeader(XRegisterTag, width + 2, 1);
            owner.LiteralOperand(atom);
            for (int i = 1; i < width; ++i)
            {
                owner.Operand(XRegisterTag, i);
            }
            owner.Operand(YRegisterTag, 2);
            owner.Operand(XRegisterTag, width);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 1);
            owner.MoveToX0(YRegisterTag, 3);
            owner.EmitLine(new BeamSourceLocation(location.File, append.SourceLine));
            EmitAppendTail(4);
            Mark(fallback);
            EmitOwnedRecordHeap(ConsHeapWords, 4);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 3), 2, 2);
            EmitRegisterTailTarget(skip, 3);
            Mark(complete);
            owner.EmitNilTest(XRegisterTag, 0, info);
            EmitGeneralFrame(3, 1, 2);
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                1
            );
            suffix(skipSuffix, ended);
            owner.MoveToX0(YRegisterTag, 1);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 1);
            EmitEntryCall(new EntryCall(
                finish,
                module,
                [],
                []
            ));
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.MoveToX0(YRegisterTag, 0);
            var at = new BeamSourceLocation(location.File, last.SourceLine);
            if (at != CallLocation(finish, location))
            {
                owner.EmitLine(at);
            }
            EmitAppendTail(1);

            return true;

            Action<int, int>? ReadChunk(Expr.Case choice, Erlang.Pattern.Variable argument, HashSet<string> bound)
            {
                if (choice is not
                    {
                        Value: Expr.Tuple { Items: [Expr.Variable value] },
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [AliasPattern alias] }],
                            Body: Expr.List
                            {
                                Items: [Expr.Tuple
                                {
                                    Items: [
                                    Expr.Literal { Value: Atom result }, Expr.Call { Arguments: [Expr.Variable parameter] } transform
                                ]
                                }], Tail: null
                            }
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [var empty] }], Body: var none }
                        ]
                    } || value.Name != argument.Name || !TryReadPatternAlias(alias, out var capture, out var shape)
                    || shape is not Erlang.Pattern.List { Items: [var any], Tail: var discarded }
                    || !IsEffectWildcard(any) || discarded is null || !IsEffectWildcard(discarded) || !BindOnce(bound, capture)
                    || parameter.Name != capture.Name || !IsEmptyListPattern(empty) || !IsNilExpression(none)
                    || !TryResolveOrdinaryCallTarget(transform, out var target))
                {
                    return null;
                }

                return (skipLabel, joinLabel) =>
                {
                    owner.EmitNonemptyList(2, skipLabel);
                    owner.MoveToX0(XRegisterTag, 2);
                    EmitEntryCall(new EntryCall(
                        transform,
                        target,
                        [],
                        []
                    ));
                    EmitOwnedRecordHeap(3 + ConsHeapWords, 1);
                    owner.EmitTupleHeader(XRegisterTag, 2);
                    owner.LiteralOperand(result);
                    owner.Operand(XRegisterTag, 0);
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        YRegisterTag,
                        0
                    );
                    JumpTo(joinLabel);
                    Mark(skipLabel);
                    owner.EmitConstant(Nil.Value, 0, YRegisterTag);
                    Mark(joinLabel);
                };
            }
        }
    }
}
