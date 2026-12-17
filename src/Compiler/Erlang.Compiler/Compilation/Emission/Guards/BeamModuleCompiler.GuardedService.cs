using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitGuardedServiceStart(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable option], Tail: null }],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Call
                        {
                            Module: ErlangModuleNames.Module, Function: AutoImportNames.GroupLeader, DynamicRemote: false,
                            Arguments: [Expr.Call lookup, Expr.Call { Function: AutoImportNames.Self, Arguments.Count: 0 } self]
                        } attach,
                        Expr.Case
                        {
                            Value: Expr.Catch { Operand: Expr.Call probe },
                            Clauses: [
                            { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom pass }], Body: Expr.Literal },
                            {
                                Guard: null, Patterns: [var any], Body: Expr.Sequence
                                {
                                    Items: [
                                        Expr.Call { Arguments: [Expr.Variable input, var explanation, var values] } warn,
                                        Expr.Call { Arguments: [var refused] } fail
                                    ]
                                }
                            }
                            ]
                        },
                        Expr.Call { Function: AutoImportNames.ProcessFlag, Arguments: [Expr.Literal flag, Expr.Literal setting] } configure,
                        Expr.Case
                        {
                            Value: Expr.Call { Arguments: [Expr.Variable parameter] } prepare,
                            Clauses: [
                            { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom ready }], Body: Expr.Literal },
                            {
                                Guard: null, Patterns: [AliasPattern alias], Body: Expr.Sequence
                                {
                                    Items: [
                                        Expr.Call
                                    {
                                        Arguments: [
                                            Expr.Variable arg, var message, Expr.List { Items: [Expr.Variable reason, Expr.Variable info], Tail: null }
                                        ]
                                    } report,
                                        Expr.Call { Arguments: [Expr.Variable original] } abort
                                    ]
                                }
                            }
                            ]
                        } decision,
                        Expr.Try
                        {
                            After: null, Clauses.Count: 0,
                            Body: Expr.Sequence
                            {
                                Items: [
                                Expr.Call { Arguments: [Expr.Fun { SelfName: null, Clauses: [{ Guard: null, Patterns.Count: 0 }] } callback] } start,
                                Expr.Call { Arguments.Count: 0 } setup, var result
                            ]
                            },
                            Catches: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [
                                        var ignored, Erlang.Pattern.Variable error, Erlang.Pattern.Variable trace
                                    ]
                                    }],
                                    Body: Expr.Sequence
                                    {
                                        Items: [
                                        Expr.Match
                                        {
                                            Pattern: Erlang.Pattern.Variable text,
                                            Value: Expr.Call
                                            {
                                                Arguments: [var format, Expr.List
                                                {
                                                    Items: [Expr.Variable detail, Expr.Variable stack], Tail: null
                                                }]
                                            } render
                                        },
                                        Expr.Call { Arguments: [var level, Expr.Variable output, var metadata] } log,
                                        Expr.Call
                                        {
                                            Arguments: [Expr.Tuple
                                            {
                                                Items: [
                                            Expr.Literal tag, Expr.Tuple { Items: [Expr.Variable value, var suffix] }
                                        ]
                                            }]
                                        } reject
                                    ]
                                    }
                                }
                            ]
                        }
                    ]
                    }
                }
            ] || IsWildcard(option) || !IsEffectWildcard(any) || !IsEffectWildcard(ignored)
                || !DistinctBindings(
                    option,
                    error,
                    trace,
                    text
                ) || self.DynamicRemote || configure.DynamicRemote || !owner.ResolvesErlangBif(self)
                || !owner.ResolvesErlangBif(configure) || ReadEntryCall(lookup, []) is not { } fetch
                || ReadEntryCall(probe, []) is not { } test
                || !TryReadPatternAlias(alias, out var response, out var product)
                || product is not Erlang.Pattern.Tuple
                {
                    Items: [Erlang.Pattern.Literal { Value: Atom failure }, Erlang.Pattern.Tuple
                    {
                        Items: [
                        Erlang.Pattern.Variable left, Erlang.Pattern.Variable right
                    ]
                    }]
                }
                || !DistinctBindings(
                    option,
                    response,
                    left,
                    right
                )
                || option.Name != input.Name || option.Name != parameter.Name || option.Name != arg.Name
                || left.Name != reason.Name || right.Name != info.Name || response.Name != original.Name
                || detail.Name != error.Name || value.Name != error.Name || trace.Name != stack.Name || text.Name != output.Name
                || ClosureCaptures.Capture(callback, new Dictionary<string, Term> { [option.Name] = Nil.Value }).Count != 0
                || !AttributeLiteral.TryNormalizeConstant(explanation, out var diagnostic)
                || !AttributeLiteral.TryNormalizeConstant(values, out var details)
                || !AttributeLiteral.TryNormalizeConstant(refused, out var failureReason)
                || !AttributeLiteral.TryNormalizeConstant(message, out var description)
                || !AttributeLiteral.TryNormalizeConstant(result, out var success)
                || !AttributeLiteral.TryNormalizeConstant(format, out var template)
                || !AttributeLiteral.TryNormalizeConstant(level, out var severity)
                || !AttributeLiteral.TryNormalizeConstant(metadata, out var context)
                || !AttributeLiteral.TryNormalizeConstant(suffix, out var ending)
                || !TryResolveOrdinaryCallTarget(warn, out var warning)
                || !TryResolveOrdinaryCallTarget(prepare, out var preparation)
                || !TryResolveOrdinaryCallTarget(report, out var reporting)
                || !TryResolveOrdinaryCallTarget(start, out var spawn)
                || !TryResolveOrdinaryCallTarget(setup, out var initialize)
                || !TryResolveOrdinaryCallTarget(render, out var rendering)
                || !TryResolveOrdinaryCallTarget(log, out var logging)
                || !TryResolveOrdinaryCallTarget(fail, out var failed, allowControlTransfer: true)
                || !TryResolveOrdinaryCallTarget(abort, out var failureModule, allowControlTransfer: true)
                || !TryResolveOrdinaryCallTarget(reject, out var rejection, allowControlTransfer: true)
                || failed != ErlangModuleNames.Module || failureModule != failed || fail.Function != AutoImportNames.Error
                || abort.Function != AutoImportNames.Error)
            {
                return false;
            }

            int entry = owner.nextLabel - 2;
            int caught = Label();
            int atom = Label();
            int handler = Label();
            int no = Label();
            int invalid = Label();
            owner.EmitNonemptyList(0, entry);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.EmitNilTest(XRegisterTag, 2, entry);
            EmitFrameAllocation(2, 2);
            EmitFrameInitialization(1, 2);
            SaveOutgoingX(1, 0);
            EmitEntryCall(fetch);
            owner.Op(BifZero, BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Self, 0));
            owner.Operand(XRegisterTag, 1);
            var previous = EmitBranchCall(attach, CallLocation(lookup, location));

            owner.Op(CatchEnter, YRegisterTag, 1);
            owner.Operand(LabelTag, caught);
            EmitEntryCall(test, previous);
            previous = CallLocation(probe, previous);
            Mark(caught);
            owner.Op(CatchEnd, YRegisterTag, 1);
            owner.EmitAtomTest(0, pass.Name, no);
            owner.EmitConstant(setting.Value, 1);
            owner.EmitConstant(flag.Value, 0);
            previous = EmitBranchCall(configure with { Module = ErlangModuleNames.Module }, previous);
            ReloadOutgoingY(0, 0);
            previous = EmitBranchCall(prepare with { Module = preparation }, previous);
            SaveOutgoingX(0, 1);
            EmitCheckedPairSelector(failure, atom, invalid);
            owner.EmitTuplePart(0, 1, 0);
            EmitTupleArityGuard(0, 2, invalid);
            EmitOwnedRecordHeap(2 * ConsHeapWords, 1);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 2);
            owner.EmitConstant(description, 1);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 1);
            previous = EmitBranchCall(report with { Module = reporting }, previous);
            ReloadOutgoingY(0, 0);
            EmitPreparedFrameTail(new EntryCall(
                abort,
                failureModule,
                [],
                []
            ), previous, 1);

            Mark(atom);
            owner.EmitAtomTest(0, ready.Name, invalid);
            owner.EmitClosureAllocation(0, 0, 1);
            EmitGeneralClosure(callback, heapChecked: true);
            owner.Op(TryEnter, YRegisterTag, 0);
            owner.Operand(LabelTag, handler);
            EmitFrameInitialization(1, 2);
            previous = EmitBranchCall(start with { Module = spawn }, owner.lastEmittedLine);
            previous = EmitBranchCall(setup with { Module = initialize }, previous);
            owner.Op(TryEnd, YRegisterTag, 0);
            owner.EmitConstant(success, 0);
            owner.EmitFrameReturn(2);
            Mark(handler);
            owner.Op(TryCase, YRegisterTag, 0);
            SaveOutgoingX(1, 1);
            owner.MoveToX0(XRegisterTag, 2);
            owner.instructions.WriteByte(BuildStacktrace);
            EmitOwnedRecordHeap(2 * ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 1), 0, 1);
            EmitRangeTrim(1, 1);
            owner.EmitConstant(template, 0);
            previous = EmitBranchCall(render with { Module = rendering }, previous);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(context, 2);
            owner.EmitConstant(severity, 0);
            previous = EmitBranchCall(log with { Module = logging }, previous);
            EmitOwnedRecordHeap(6, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(YRegisterTag, 0);
            owner.LiteralOperand(ending);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(tag.Value);
            owner.Operand(XRegisterTag, 0);
            EmitPreparedFrameTail(new EntryCall(
                reject,
                rejection,
                [],
                []
            ), previous, 1);

            Mark(no);
            owner.EmitConstant(diagnostic, 1);
            owner.EmitConstant(details, 2);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(2, 0);
            previous = EmitBranchCall(warn with { Module = warning }, owner.lastEmittedLine);
            owner.EmitConstant(failureReason, 0);
            EmitPreparedFrameTail(new EntryCall(
                fail,
                failed,
                [],
                []
            ), previous, 0);
            Mark(invalid);
            if (CaseSourceLocation(decision) is { } source)
            {
                owner.EmitLine(source);
            }
            owner.Op(CaseEnd, YRegisterTag, 1);

            return true;
        }
    }
}
