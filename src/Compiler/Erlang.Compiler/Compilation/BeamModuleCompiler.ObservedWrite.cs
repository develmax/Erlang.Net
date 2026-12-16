using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ObservedWrite(
            Expr.Call Start,
            string? Module,
            Expr.Match First,
            Atom Ok,
            Expr.Call Lookup,
            string? LookupModule,
            Expr.Match Second,
            Atom Property,
            Atom Reply,
            Expr.Call Finish,
            string? FinishModule,
            Term Option,
            Term Success,
            Atom Failure,
            int Width,
            Expr.Case Report,
            Expr.Call Check,
            Term Level,
            Term Metadata,
            Term Message,
            Atom Writer,
            Atom Method,
            Atom Result
        );

        private ObservedWrite? ReadObservedWrite(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                    {
                        Patterns: [Erlang.Pattern.Variable data, Erlang.Pattern.Variable state], Guard: Expr.Call test,
                        Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match
                            {
                                Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom ok }, Erlang.Pattern.Variable token] },
                                Value: Expr.Call
                                {
                                    Arguments: [
                                    Expr.Variable input, Expr.Variable bytes,
                                    Expr.Call { DynamicRemote: false, Function: AutoImportNames.Self, Arguments.Count: 0 } self
                                ]
                                } start
                            } first,
                            Expr.Match
                            {
                                Pattern: MapPattern
                                {
                                    Fields: [
                                        { Key: Expr.Literal { Value: Atom key }, Value: Erlang.Pattern.Variable handle }
                                ]
                                },
                                Value: Expr.Call lookup
                            } second,
                            Expr.Receive
                            {
                                Timeout: null, After: null, Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [
                                            Erlang.Pattern.Variable ack, Erlang.Pattern.Literal { Value: Atom reply }
                                        ]
                                    }],
                                    Body: Expr.Sequence
                                    {
                                        Items: [
                                            Expr.Call { Arguments: [Expr.Variable original, var option] } finish, var success
                                        ]
                                    }
                                },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [
                                            Erlang.Pattern.Literal { Value: Atom failure }, Erlang.Pattern.Variable signal, .., Erlang.Pattern.Variable reason
                                        ]
                                    } eventTuple],
                                    Body: Expr.Sequence
                                    {
                                        Items: [
                                            Expr.Case report, Expr.Tuple { Items: [Expr.Literal { Value: Atom result }, Expr.Variable returned] }
                                        ]
                                    }
                                }
                                ]
                            }
                        ]
                        }
                    }
                ] || !DistinctBindings(
                    data,
                    state,
                    token,
                    handle,
                    reason
                ) || !IsDirectStateBif(test, AutoImportNames.IsBinary, data.Name)
                    || state.Name != input.Name || data.Name != bytes.Name || !owner.ResolvesErlangBif(self)
                    || !MatchesVariables(lookup.Arguments, state) || handle.Name != ack.Name || token.Name != original.Name
                    || signal.Name != token.Name || reason.Name != returned.Name || !TryResolveOrdinaryCallTarget(start, out var module)
                    || !TryResolveOrdinaryCallTarget(lookup, out var get) || !TryResolveOrdinaryCallTarget(finish, out var done)
                    || !AttributeLiteral.TryNormalizeConstant(option, out var argument)
                    || !AttributeLiteral.TryNormalizeConstant(success, out var accepted)
                    || !ReadFixedLog(
                        report,
                        out var check,
                        out var metadata,
                        out var level,
                        out var message,
                        out var item
                    )
                    || item is not Expr.Variable value || value.Name != reason.Name
                    || report.Clauses[0].Body is not Expr.Call
                    {
                        Arguments: [Expr.Literal { Value: Atom writer }, Expr.Literal { Value: Atom method }, _]
                    })
            {
                return null;
            }

            var names = new HashSet<string>(StringComparer.Ordinal) { data.Name, state.Name, token.Name, handle.Name, reason.Name };
            foreach (var field in eventTuple.Items.Skip(2).SkipLast(1))
            {
                if (!IsEffectWildcard(field) && (field is not Erlang.Pattern.Variable variable || !BindOnce(names, variable)))
                {
                    return null;
                }
            }

            return new(
                start,
                module,
                first,
                ok,
                lookup,
                get,
                second,
                key,
                reply,
                finish,
                done,
                argument,
                accepted,
                failure,
                eventTuple.Items.Count,
                report,
                check,
                level,
                metadata,
                message,
                writer,
                method,
                result
            );
        }

        private bool TryEmitObservedWrite(FunctionDefinition function)
        {
            if (ReadObservedWrite(function) is not { } plan)
            {
                return false;
            }

            int info = owner.nextLabel - 2;
            int scan = Label();
            int notice = Label();
            int enabled = Label();
            int answer = Label();
            int ack = Label();
            int skip = Label();
            int wait = Label();
            int invalid = Label();
            int badProperty = Label();
            int badStart = Label();
            owner.Op(IsBinary, LabelTag, info);
            owner.Operand(XRegisterTag, 0);
            EmitGeneralFrame(2, 1, 2);
            SaveOutgoingX(1, 1);
            owner.Op(BifZero, BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Self, 0));
            owner.Operand(XRegisterTag, 2);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            var at = EmitBranchCall(plan.Start with { Module = plan.Module }, location);
            SaveOutgoingX(0, 0);
            owner.EmitRecordTest(
                badStart,
                XRegisterTag,
                0,
                plan.Ok,
                2
            );
            ReloadOutgoingY(1, 0);
            EmitFrameInitialization(1, 2);
            at = EmitBranchCall(plan.Lookup with { Module = plan.LookupModule }, at);
            EmitMapTypeTest(0, badProperty);
            EmitKnownMapFields(
                XRegisterTag,
                0,
                badProperty,
                (plan.Property, YRegisterTag, 1)
            );
            owner.Op(GetTupleElement, YRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(YRegisterTag, 0);
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleArityDispatch(skip, [(2, ack), (plan.Width, notice)]);
            Mark(notice);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitAtomTest(1, plan.Failure.Name, skip);
            owner.Op(ExactEqualTest, LabelTag, skip);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(YRegisterTag, 0);
            SaveOutgoingX(0, 1);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitConstant(((Expr.Literal)plan.Check.Arguments[1]).Value, 1);
            EmitFrameInitialization(0, 1);
            owner.EmitConstant(plan.Level, 0);
            EmitBranchCall(plan.Check, at);
            owner.Op(GetTupleElement, YRegisterTag, 1);
            owner.Operand(BeamWire.UnsignedTag, plan.Width - 1);
            owner.Operand(YRegisterTag, 1);
            EmitBooleanSelector(enabled, answer, invalid);
            EmitOwnedRecordHeap(ConsHeapWords, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 1), null, 3);
            owner.EmitConstant(plan.Level, 1);
            owner.EmitConstant(plan.Message, 2);
            owner.EmitConstant(plan.Metadata, 0);
            Call(plan.Writer.Name, plan.Method.Name, 4);
            Mark(answer);
            EmitStackPair(plan.Result, 1, 2);

            Mark(ack);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitAtomTest(0, plan.Reply.Name, skip);
            owner.Op(ExactEqualTest, LabelTag, skip);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(YRegisterTag, 1);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitConstant(plan.Option, 1);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(2, 0);
            EmitBranchCall(plan.Finish with { Module = plan.FinishModule }, at);
            owner.EmitConstant(plan.Success, 0);
            owner.EmitFrameReturn(0);

            Mark(skip);
            owner.Op(LoopReceiveEnd, LabelTag, scan);
            Mark(wait);
            owner.Op(Wait, LabelTag, scan);
            EmitBooleanCaseFailure(invalid, CaseSourceLocation(plan.Report));
            EmitBinaryDetailBadMatch(badProperty, plan.Second, plan.Lookup);
            EmitBinaryDetailBadMatch(badStart, plan.First, plan.Start);

            return true;
        }
    }
}
