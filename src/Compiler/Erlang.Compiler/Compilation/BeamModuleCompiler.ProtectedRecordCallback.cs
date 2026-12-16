using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool HasCallbackStateInputs(FunctionDefinition function, Expr.Call recursion, Expr.RecordAccess read)
        {
            bool SameRecord(Expr expression) => expression switch
            {
                Expr.RecordUpdate update => update.Name == read.Name && update.Arity == read.Arity,
                Expr.RecordConstruction record => record.Definition.Name == read.Name
                    && RecordExpressions.Create(record).Items.Count == read.Arity,
                Expr.Case choice => choice.Clauses.Count > 0 && choice.Clauses.All(row => SameRecord(row.Body)),
                _ => false
            };

            bool seeded = false;

            return HasOnlyLocalCalls(
                function,
                3,
                (caller, call) =>
            {
                if (ReferenceEquals(call, recursion))
                {
                    return true;
                }
                if (call.Arguments[0] is not Expr.Literal { Value: Atom })
                {
                    return false;
                }

                seeded = true;
                if (SameRecord(call.Arguments[2]))
                {
                    return true;
                }
                if (call.Arguments[2] is not Expr.Variable state)
                {
                    return false;
                }

                // Direct elements in a strict list argument dominate entry. A
                // nested case, lambda or short-circuit expression does not.
                if (call.Arguments[1] is Expr.List args
                    && args.Items.OfType<Expr.RecordAccess>().Any(value => value.Name == read.Name
                        && value.Arity == read.Arity && value.Value is Expr.Variable record && record.Name == state.Name))
                {
                    return true;
                }

                foreach (var row in caller.Clauses)
                {
                    if (row.Body is Expr.Sequence { Items: [.., Expr.Match { Pattern: Erlang.Pattern.Variable binding } match, var tail] }
                        && ReferenceEquals(tail, call) && binding.Name == state.Name && SameRecord(match.Value))
                    {
                        return true;
                    }

                    if (row.Body is Expr.Fun { SelfName: null, Clauses: [{ Patterns: [], Body: Expr.Sequence body }] }
                        && body.Items.Any(step => step is Expr.Match { Value: var source } && ReferenceEquals(source, call)))
                    {
                        int index = row.Patterns.ToList().FindIndex(item => item is Erlang.Pattern.Variable variable && variable.Name == state.Name);

                        return index >= 0 && !owner.IsDeclaredNative((caller.Name, caller.Arity))
                            && HasProvenRecordInput(
                                caller,
                                index,
                                read.Name,
                                read.Arity
                            );
                    }
                }

                return false;
            }
            ) && seeded;
        }

        private bool TryEmitProtectedRecordCallback(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable method, Erlang.Pattern.Variable args, Erlang.Pattern.Variable state],
                    Guard: Expr.Call check,
                    Body: Expr.Try
                    {
                        After: null, Body: Expr.Call
                        {
                            Arguments: [
                            Expr.RecordAccess { Value: Expr.Variable source } read, Expr.Variable name, Expr.Variable input
                        ]
                        } apply,
                        Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Variable returned],
                                Body: Expr.RecordUpdate { Value: Expr.Variable origin, Fields: [{ Value: Expr.Variable payload } field] } update
                            }
                        ],
                        Catches: [
                            {
                                Guard: null,
                                Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Variable cls, Erlang.Pattern.Variable reason, Erlang.Pattern.Variable trace]
                                }],
                                Body: Expr.Sequence
                                {
                                    Items: [
                                    Expr.If
                                    {
                                        Clauses: [
                                        {
                                            Guard: Expr.Binary
                                            {
                                                Operator: ErlangOperators.ExactNotEqual, Left: Expr.Variable selector,
                                                Right: Expr.Literal { Value: Atom stop }
                                            },
                                            Body: Expr.Call
                                            {
                                                Module: null, DynamicRemote: false, Arguments: [
                                                Expr.Literal { Value: Atom cleanup }, Expr.List
                                                {
                                                    Tail: null, Items: [
                                                    Expr.Tuple { Items: [Expr.Literal tag, Expr.Tuple failure] },
                                                    Expr.RecordAccess { Value: Expr.Variable current } context
                                                ]
                                                }, Expr.Variable original
                                            ]
                                            } retry
                                        },
                                        { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: Expr.Literal }
                                    ]
                                    },
                                    Expr.Call { Module: ErlangModuleNames.Module, DynamicRemote: false, Function: ErlangRaiseBifNames.Raise } raise
                                ]
                                }
                            }
                        ]
                    }
                }
            ] || !DistinctBindings(
                method,
                args,
                state,
                returned
            ) || !DistinctBindings(
                method,
                args,
                state,
                cls,
                reason,
                trace
            )
                || !IsTypeCheck(check, AutoImportNames.IsAtom, method.Name) || !IsApplyBif(apply)
                || source.Name != state.Name || name.Name != method.Name || input.Name != args.Name
                || origin.Name != state.Name || payload.Name != returned.Name || update.Name != read.Name || update.Arity != read.Arity
                || selector.Name != method.Name || retry.Function != function.Name || !cleanup.Equals(stop)
                || !MatchesVariables(
                    failure.Items,
                    cls,
                    reason,
                    trace
                ) || !MatchesVariables(
                    raise.Arguments,
                    cls,
                    reason,
                    trace
                )
                || current.Name != state.Name || original.Name != state.Name || context.Name != read.Name || context.Arity != read.Arity
                || !HasCallbackStateInputs(function, retry, read))
            {
                return false;
            }

            int handler = Label();
            int propagate = Label();
            owner.EmitTuplePart(2, read.Index, 3);
            EmitFrameAllocation(4, 5);
            EmitFrameInitialization(0, 2);
            SaveOutgoingX(2, 2);
            SaveOutgoingX(0, 3);
            owner.Op(TryEnter, YRegisterTag, 4);
            owner.Operand(LabelTag, handler);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.MoveToX0(XRegisterTag, 3);
            EmitEntryCall(new EntryCall(
                apply,
                ErlangModuleNames.Module,
                [],
                []
            ));
            owner.Op(TryEnd, YRegisterTag, 4);
            EmitOwnedRecordHeap(read.Arity + 1, 1);
            EmitStackRecordUpdate(
                read.Arity,
                2,
                true,
                (field.Index, XRegisterTag, 0, 0)
            );
            owner.EmitFrameReturn(5);

            Mark(handler);
            owner.Op(TryCase, YRegisterTag, 4);
            SaveOutgoingX(0, 1);
            SaveOutgoingX(1, 4);
            owner.MoveToX0(XRegisterTag, 2);
            owner.instructions.WriteByte(BuildStacktrace);
            SaveOutgoingX(0, 0);
            owner.Op(ExactNotEqualTest, LabelTag, propagate);
            owner.EmitTypedRegister(3, AtomTypeBits, registerTag: YRegisterTag);
            owner.LiteralOperand(stop);
            EmitOwnedRecordHeap(4 + 3 + 2 * ConsHeapWords, 0);
            EmitSavedRecordField(2, context.Index, 0);
            owner.EmitTupleHeader(XRegisterTag, 3, 1);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(YRegisterTag, 4);
            owner.Operand(YRegisterTag, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(tag.Value);
            owner.Operand(XRegisterTag, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 1);
            ReloadOutgoingY(2, 2);
            EmitFrameInitialization(2, 4);
            owner.EmitConstant(cleanup, 0);
            var previous = EmitBranchCall(retry, CallLocation(apply, location));
            Mark(propagate);
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(4, 1);
            ReloadOutgoingY(1, 0);
            EmitPreparedFrameTail(new EntryCall(
                raise,
                raise.Module,
                [],
                []
            ), previous, 5);

            return true;
        }

        private bool TryEmitCapturedRecordSummary(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not { SelfName: null, CaptureCount: 2, GuardFailure: null }
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable state, Erlang.Pattern.Variable options],
                        Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable first,
                                Value: Expr.Call
                                {
                                    Arguments: [
                                    Expr.Literal start, Expr.List { Items: [Expr.Variable option], Tail: null }, Expr.Variable original
                                ]
                                } initialize
                            },
                            Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable second,
                                Value: Expr.Call { Arguments: [var baseId, Expr.Literal root, Expr.Variable next] } run
                            },
                            Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable output, Value: Expr.List { Items.Count: > 0, Tail: null } summary
                            },
                            Expr.Call
                            {
                                Arguments: [
                                Expr.Literal stop, Expr.List
                                {
                                    Tail: null, Items: [
                                    Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable data] },
                                    Expr.RecordAccess { Value: Expr.Variable source } read
                                ]
                                }, Expr.Variable final
                            ]
                            } cleanup,
                            Expr.Call { Arguments: [Expr.Literal value] } exit
                        ]
                        }
                    }
                ]
                || !DistinctBindings(
                    state,
                    options,
                    first,
                    second,
                    output
                ) || option.Name != options.Name || original.Name != state.Name
                || next.Name != first.Name || data.Name != output.Name || source.Name != second.Name || final.Name != second.Name
                || summary.Items.Count + 1 >= FirstReservedXRegister || !AttributeLiteral.TryNormalizeConstant(baseId, out var initial)
                || !TryResolveOrdinaryCallTarget(initialize, out var open) || !TryResolveOrdinaryCallTarget(run, out var worker)
                || !TryResolveOrdinaryCallTarget(cleanup, out var close)
                || !TryResolveOrdinaryCallTarget(exit, out var leave, allowControlTransfer: true))
            {
                return false;
            }

            var fields = new List<(Term Key, Expr.RecordAccess Access)>();
            foreach (var item in summary.Items)
            {
                if (item is not Expr.Tuple { Items: [Expr.Literal label, Expr.RecordAccess { Value: Expr.Variable record } access] }
                    || record.Name != second.Name || access.Name != read.Name || access.Arity != read.Arity)
                {
                    return false;
                }
                fields.Add((label.Value, access));
            }

            int failed = Label();
            EmitFrameAllocation(2, 0, ConsHeapWords);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            owner.EmitConstant(start.Value, 0);
            var at = EmitBranchCall(initialize with { Module = open }, location);
            owner.EmitConstant(root.Value, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            owner.EmitConstant(initial, 0);
            at = EmitBranchCall(run with { Module = worker }, at);
            owner.EmitRecordTest(
                failed,
                XRegisterTag,
                0,
                Term.A(read.Name),
                read.Arity
            );
            EmitOwnedRecordHeap((3 + ConsHeapWords) * fields.Count + 3 + 2 * ConsHeapWords, 1);
            for (int index = 0; index < fields.Count; index++)
            {
                owner.EmitTuplePart(0, fields[index].Access.Index, index + 1);
            }

            int? tail = null;
            for (int index = fields.Count - 1; index >= 0; index--)
            {
                int target = index + 1;
                owner.EmitTupleHeader(XRegisterTag, 2, target);
                owner.LiteralOperand(fields[index].Key);
                owner.Operand(XRegisterTag, target);
                EmitBranchCons(() => owner.Operand(XRegisterTag, target), tail, target);
                tail = target;
            }

            owner.EmitTuplePart(0, read.Index, 2);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 2), null, 2);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(tag.Value);
            owner.Operand(XRegisterTag, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 2, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            owner.EmitConstant(stop.Value, 0);
            at = EmitBranchCall(cleanup with { Module = close }, at);
            owner.EmitConstant(value.Value, 0);
            EmitPreparedFrameTail(new EntryCall(
                exit,
                leave,
                [],
                []
            ), at, 0);
            Mark(failed);
            var accessSite = fields[0].Access;
            owner.EmitLine(new BeamSourceLocation(accessSite.PreprocessorFile, accessSite.SourceLine));
            owner.Op(BadRecord, XRegisterTag, 0);

            return true;
        }
    }
}
