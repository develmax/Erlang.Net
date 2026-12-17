using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ProtectedCapture(
            Term Lookup,
            Atom Test,
            Integer Left,
            Integer Right,
            Expr.Call Read,
            string? Source,
            Expr.Call Visit,
            Term Option,
            Expr.Call Finish,
            string? Target,
            Term Failure
        );

        private ProtectedCapture? ReadProtectedCapture(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable mode, Erlang.Pattern.Variable option],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable flag,
                            Value: Expr.Call { Function: AutoImportNames.Get, DynamicRemote: false, Arguments: [Expr.Literal lookup] } get
                        },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable limit, Value: Expr.Case
                            {
                                Value: Expr.Variable selector, Clauses: [
                                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom special }], Body: Expr.Literal { Value: Integer small } },
                                { Guard: null, Patterns: [Erlang.Pattern.Variable any], Body: Expr.Literal { Value: Integer large } }
                                ]
                            }
                        },
                        Expr.Case
                        {
                            Value: Expr.Catch { Operand: Expr.Call read },
                            Clauses: [
                            {
                                Patterns: [Erlang.Pattern.Variable data], Guard: Expr.Call test,
                                Body: Expr.Call
                                {
                                    Arguments: [Expr.Call { Module: null, DynamicRemote: false } visit,
                                            Expr.Literal constant, Expr.Variable retained]
                                } finish
                            },
                            { Guard: null, Patterns: [var ignored], Body: Expr.Literal failed }
                            ]
                        }
                    ]
                    }
                }
            ] || !DistinctBindings(
                input,
                mode,
                option,
                flag,
                limit,
                data
            )
                || !IsWildcard(any) && !DistinctBindings(
                    input,
                    mode,
                    option,
                    flag,
                    any
                )
                || !owner.ResolvesErlangBif(get) || option.Name != selector.Name || option.Name != retained.Name
                || !MatchesVariables(read.Arguments, input, mode) || !TryResolveOrdinaryCallTarget(read, out var source)
                || !IsEffectWildcard(ignored) || !IsListGuard(test, data.Name)
                || !MatchesVariables(
                    visit.Arguments,
                    data,
                    limit,
                    flag
                ) || !entries.ContainsKey((visit.Function, 3))
                || !TryResolveOrdinaryCallTarget(finish, out var target))
            {
                return null;
            }

            return new(
                lookup.Value,
                special,
                small,
                large,
                read,
                source,
                visit,
                constant.Value,
                finish,
                target,
                failed.Value
            );
        }

        private bool TryEmitProtectedCapture(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || ReadProtectedCapture(function) is not { } plan)
            {
                return false;
            }

            int alternative = Label();
            int join = Label();
            int handler = Label();
            int reject = Label();
            EmitFrameAllocation(3, 4);
            EmitFrameInitialization(3, 4, 0);
            SaveOutgoingX(2, 2);
            owner.Op(BifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Get, 1));
            owner.LiteralOperand(plan.Lookup);
            owner.Operand(YRegisterTag, 1);
            owner.EmitAtomTest(2, plan.Test.Name, alternative);
            owner.EmitConstant(plan.Left, 0, YRegisterTag);
            JumpTo(join);
            Mark(alternative);
            owner.EmitConstant(plan.Right, 0, YRegisterTag);
            Mark(join);
            owner.Op(CatchEnter, YRegisterTag, 3);
            owner.Operand(LabelTag, handler);
            var at = EmitBranchCall(plan.Read with { Module = plan.Source }, location);
            Mark(handler);
            owner.Op(CatchEnd, YRegisterTag, 3);
            owner.Op(IsList, LabelTag, reject);
            owner.Operand(XRegisterTag, 0);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(1, 2);
            owner.MoveRegister(
                YRegisterTag,
                2,
                YRegisterTag,
                3
            );
            EmitRangeTrim(3, 1);
            at = EmitBranchCall(plan.Visit, at);
            ReloadOutgoingY(0, 2);
            owner.EmitConstant(plan.Option, 1);
            EmitPreparedFrameTail(new EntryCall(
                plan.Finish,
                plan.Target,
                [],
                []
            ), at, 1);
            Mark(reject);
            owner.EmitConstant(plan.Failure, 0);
            owner.EmitFrameReturn(4);

            return true;
        }

        private (long Low, long High)? ReadProtectedCaptureBounds(FunctionDefinition function, Expr.Call recurse)
        {
            long low = long.MaxValue;
            long high = long.MinValue;
            if (!HasOnlyLocalCalls(
                function,
                3,
                (caller, call) =>
            {
                if (ReferenceEquals(recurse, call))
                {
                    return true;
                }
                if (ReadProtectedCapture(caller) is not { } flow || !ReferenceEquals(call, flow.Visit)
                    || TermOrderLowerBound(flow.Left) is not { } left || TermOrderLowerBound(flow.Right) is not { } right)
                {
                    return false;
                }
                low = Math.Min(low, Math.Min(left, right));
                high = Math.Max(high, Math.Max(left, right));

                return true;
            }
            ) || low > high)
            {
                return null;
            }

            return (low, high);
        }

        private bool TryEmitBoundedCapturedMapper(FunctionDefinition function)
        {
            if (!function.IsRecursiveListMapper || function.IsStrictRecursiveListMapper || !CanUseEntryTypeFacts()
                || recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [
                            Erlang.Pattern.List { Items: [Erlang.Pattern.Variable item], Tail: Erlang.Pattern.Variable rest },
                            Erlang.Pattern.Variable limit, Erlang.Pattern.Variable flag
                        ],
                    Body: Expr.List
                    {
                        Items: [Expr.Case
                        {
                            Value: Expr.Variable value,
                            Clauses: [
                            {
                                Patterns: [Erlang.Pattern.Literal special], Guard: Expr.Variable enabled, Body: var alternate
                            },
                            {
                                Patterns: [Erlang.Pattern.Variable high],
                                Guard: Expr.Binary
                                {
                                    Operator: ErlangOperators.Greater, Left: Expr.Variable actual, Right: Expr.Variable bound
                                },
                                Body: Expr.List
                                {
                                    Items: [
                                            var prefix, Expr.Call { Arguments: [Expr.Variable element, Expr.Literal basis] } transform, var suffix
                                        ], Tail: null
                                }
                            },
                            { Guard: null, Patterns: [Erlang.Pattern.Variable passthrough], Body: Expr.Variable unchanged }
                                ]
                        }],
                        Tail: Expr.Call { Module: null, DynamicRemote: false } recurse
                    }
                },
                { Guard: null, Patterns: [var nil, var first, var second], Body: Expr.Literal { Value: Nil } },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable bad, var unused1, var unused2],
                    Body: Expr.Call
                    {
                        Module: ErlangModuleNames.Module, DynamicRemote: false, Function: AutoImportNames.Error,
                        Arguments: [Expr.Tuple
                        {
                            Items: [
                                Expr.Literal { Value: Atom { Name: ErlangErrorReasons.BadGenerator } }, Expr.Variable invalid
                            ]
                        }]
                    }
                }
                ] || !IsEmptyListPattern(nil) || !IsEffectWildcard(first) || !IsEffectWildcard(second)
                    || !IsEffectWildcard(unused1) || !IsEffectWildcard(unused2) || invalid.Name != bad.Name || IsWildcard(bad)
                    || !DistinctBindings(
                        item,
                        rest,
                        limit,
                        flag,
                        high
                    ) || !DistinctBindings(
                        item,
                        rest,
                        limit,
                        flag,
                        passthrough
                    )
                    || value.Name != item.Name || enabled.Name != flag.Name || actual.Name != high.Name || bound.Name != limit.Name
                    || element.Name != item.Name && element.Name != high.Name || unchanged.Name != passthrough.Name
                    || recurse.Function != function.Name || !MatchesVariables(
                        recurse.Arguments,
                        rest,
                        limit,
                        flag
                    )
                    || !AttributeLiteral.TryNormalizeConstant(alternate, out var replacement)
                    || !AttributeLiteral.TryNormalizeConstant(prefix, out var start)
                    || !AttributeLiteral.TryNormalizeConstant(suffix, out var end)
                    || !TryResolveOrdinaryCallTarget(transform, out var target)
                    || ReadProtectedCaptureBounds(function, recurse) is not { } range)
            {
                return false;
            }

            int compare = Label();
            int join = Label();
            int empty = Label();
            int improper = Label();
            owner.EmitNonemptyList(0, empty);
            EmitFrameAllocation(3, 4);
            EmitFrameInitialization(1, 2);
            SaveOutgoingX(2, 2);
            SaveOutgoingX(1, 3);
            owner.EmitListParts(
                0,
                YRegisterTag,
                1,
                YRegisterTag,
                0
            );
            owner.Op(ExactEqualTest, LabelTag, compare);
            owner.Operand(YRegisterTag, 1);
            owner.LiteralOperand(special.Value);
            owner.EmitAtomTest(2, ErlangBooleanAtoms.True, compare);
            owner.EmitConstant(replacement, 1, YRegisterTag);
            JumpTo(join);

            Mark(compare);
            owner.Op(IsLess, LabelTag, join);
            owner.EmitTypedRegister(
                1,
                IntegerTypeBits,
                range.Low,
                range.High
            );
            owner.Operand(YRegisterTag, 1);
            owner.EmitConstant(basis.Value, 1);
            ReloadOutgoingY(1, 0);
            EmitFrameInitialization(1, 2);
            var previous = EmitBranchCall(transform with { Module = target }, location);
            EmitOwnedRecordHeap(ConsHeapWords * 2, 1);
            owner.Op(PutList, XRegisterTag, 0);
            owner.LiteralOperand(Term.List(end));
            owner.Operand(XRegisterTag, 0);
            EmitBranchCons(() => owner.LiteralOperand(start), 0, 0);
            SaveOutgoingX(0, 1);
            Mark(join);
            ReloadOutgoingY(2, 2);
            ReloadOutgoingY(3, 1);
            ReloadOutgoingY(0, 0);
            owner.MoveRegister(
                YRegisterTag,
                1,
                YRegisterTag,
                3
            );
            EmitRangeTrim(3, 1);
            if (previous != location)
            {
                owner.EmitLine(location);
            }
            owner.EmitFieldCall(3, entries[(function.Name, 3)]);
            ReturnSavedHead();
            owner.EmitMappingEnd(empty, improper);

            return true;
        }
    }
}
