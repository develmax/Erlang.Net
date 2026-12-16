using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ReportedTransfer(Expr.Call Report, Expr.Call Transfer, Atom? Tag);

        private ReportedTransfer? ReadReportedTransfer(Expr body, Erlang.Pattern.Variable context, Erlang.Pattern.Variable reason)
        {
            if (body is not Expr.Sequence
                {
                    Items: [Expr.Call report, Expr.Call
                    {
                        Function: AutoImportNames.Throw or AutoImportNames.Exit,
                        DynamicRemote: false, Arguments: [var argument]
                    } transfer]
                }
                || !MatchesVariables(report.Arguments, context)
                || !TryResolveOrdinaryCallTarget(report, out var module)
                || !owner.ResolvesErlangBif(transfer))
            {
                return null;
            }

            Atom? tag = null;
            if (argument is Expr.Tuple { Items: [Expr.Literal { Value: Atom marker }, var payload] })
            {
                tag = marker;
                argument = payload;
            }

            return argument is Expr.Variable value && value.Name == reason.Name
                ? new ReportedTransfer(report with { Module = module }, transfer with { Module = ErlangModuleNames.Module }, tag)
                : null;
        }

        private bool TryEmitProtectedRetry(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not
                [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable context, Value: var setup },
                            Expr.Case
                        {
                            Value: Expr.Catch { Operand: Expr.Tuple { Items: [Expr.Literal { Value: Atom marker }, Expr.Call read] } },
                            Clauses: [
                            {
                                Guard: null,
                                Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom success }, Erlang.Pattern.Variable value] }],
                                Body: Expr.Case { Value: Expr.Variable reply } inspect
                            },
                            {
                                Guard: null,
                                Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom failure }, Erlang.Pattern.Variable failed] }],
                                Body: var rejected
                            },
                            { Guard: null, Patterns: [Erlang.Pattern.Variable rest], Body: var fallback }]
                        }]
                    }
                }]
                || !DistinctBindings(input, context, value) || !DistinctBindings(input, context, failed)
                || !DistinctBindings(input, context, rest) || !marker.Equals(success) || success.Equals(failure)
                || value.Name != reply.Name || ReadProjectionChain(setup, input.Name) is not { } initial
                || !MatchesVariables(read.Arguments, context) || !TryResolveOrdinaryCallTarget(read, out var reader)
                || ReadReportedTransfer(rejected, context, failed) is not { } onFailure
                || ReadReportedTransfer(fallback, context, rest) is not { } onOther
                || inspect.Clauses is not
                [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom ready }, Erlang.Pattern.Variable data] }],
                    Body: Expr.Sequence
                    {
                        Items: [
                                Expr.Match { Pattern: Erlang.Pattern.Variable option, Value: Expr.Call lookup },
                                Expr.Match { Pattern: Erlang.Pattern.Variable selected, Value: Expr.Case choose },
                                Expr.Case decode]
                    }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom bad }, Erlang.Pattern.Variable error] }],
                    Body: var rejectedValue
                }
                ] || ready.Equals(bad) || !DistinctBindings(
                    input,
                    context,
                    value,
                    data,
                    option,
                    selected
                )
                || !DistinctBindings(
                    input,
                    context,
                    value,
                    error
                )
                || ReadReportedTransfer(rejectedValue, context, error) is not { } onBad
                || !MatchesVariables(lookup.Arguments, data) || !TryResolveOrdinaryCallTarget(lookup, out var optionModule))
            {
                return false;
            }

            Erlang.Pattern.Variable[] active = [input, context, value, data, option, selected];
            if (choose is not
                {
                    Value: Expr.Variable check, Clauses: [
                    { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom missing }], Body: Expr.Call { Arguments: [] } supply },
                    { Guard: null, Patterns: [Erlang.Pattern.Variable explicitValue], Body: Expr.Variable same }]
                }
                || option.Name != check.Name || !DistinctBindings([.. active, explicitValue])
                || explicitValue.Name != same.Name || !TryResolveOrdinaryCallTarget(supply, out var supplier)
                || decode is not
                {
                    Value: Expr.Catch { Operand: Expr.Call first },
                    Clauses: [
                        var accepted,
                    {
                        Patterns: [Erlang.Pattern.Variable reason],
                        Guard: Expr.Binary
                        {
                            Operator: ErlangOperators.ExactEqual, Left: Expr.Variable flag, Right: Expr.Literal { Value: Atom missingGuard }
                        },
                        Body: Expr.Case
                        {
                            Value: Expr.Catch { Operand: Expr.Call { Arguments: [Expr.Variable retryData, var substitute] } second },
                            Clauses: [var retried, { Guard: null, Patterns: [var ignored], Body: var forced }]
                        }
                    },
                    { Guard: null, Patterns: [Erlang.Pattern.Variable original], Body: var ordinary }]
                }
                || !DistinctBindings([.. active, reason]) || !DistinctBindings([.. active, original])
                || !IsEffectWildcard(ignored) || option.Name != flag.Name || !missing.Equals(missingGuard)
                || !MatchesVariables(first.Arguments, data, selected) || retryData.Name != data.Name
                || !TryResolveOrdinaryCallTarget(first, out var decoder) || !TryResolveOrdinaryCallTarget(second, out var retryModule)
                || !AttributeLiteral.TryNormalizeConstant(substitute, out var alternative)
                || Success(accepted, active) is not int done || Success(retried, [.. active, reason]) is not int retriedDone
                || ReadReportedTransfer(forced, context, reason) is not { } onRetry
                || ReadReportedTransfer(ordinary, context, original) is not { } onReject)
            {
                return false;
            }

            int readEnd = Label();
            int readOk = Label();
            int use = Label();
            int found = Label();
            int joined = Label();
            int converted = Label();
            int rejectedResult = Label();
            int retriedResult = Label();
            int giveUp = Label();
            int reject = Label();
            int badResult = Label();
            int failedRead = Label();
            int other = Label();
            int invalid = Label();
            const int size = 4;
            const int retained = 0;
            const int flagSlot = 1;
            const int resultSlot = 2;
            const int sourceSlot = 3;
            EmitGeneralFrame(1, 0, size);
            var at = EmitProjectionChain(initial);
            SaveOutgoingX(0, retained);

            // Each protected region ends before the next starts. The tag
            // and the result of the same catch have disjoint lifetimes.
            EnterCatch(sourceSlot, readEnd);
            var readAt = EmitBranchCall(read with { Module = reader }, at);
            EmitTaggedRegisterResult(marker);
            EndCatch(sourceSlot, readEnd);
            SaveOutgoingX(0, sourceSlot);
            Dispatch(
                sourceSlot,
                resultSlot,
                other,
                (success, readOk),
                (failure, failedRead)
            );
            Mark(readOk);
            Dispatch(
                resultSlot,
                sourceSlot,
                invalid,
                (ready, use),
                (bad, badResult)
            );
            Mark(use);
            EmitFrameInitialization(resultSlot, resultSlot + 1);
            ReloadOutgoingY(sourceSlot, 0);
            at = EmitBranchCall(lookup with { Module = optionModule }, readAt);
            SaveOutgoingX(0, flagSlot);
            owner.EmitAtomTest(0, missing.Name, found);
            var suppliedAt = EmitBranchCall(supply with { Module = supplier }, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            JumpTo(joined);
            Mark(found);
            ReloadOutgoingY(flagSlot, 1);
            Mark(joined);

            EnterCatch(resultSlot, converted);
            ReloadOutgoingY(sourceSlot, 0);
            var firstAt = EmitBranchCall(first with { Module = decoder }, suppliedAt == at ? at : new BeamSourceLocation(at.File, 0));
            EndCatch(resultSlot, converted);
            SaveOutgoingX(0, resultSlot);
            owner.Op(IsList, LabelTag, rejectedResult);
            owner.Operand(YRegisterTag, resultSlot);
            ReloadOutgoingY(resultSlot, 0);
            EmitTailLocal(done, 1, size);
            Mark(rejectedResult);
            owner.Op(ExactEqualTest, LabelTag, reject);
            owner.Operand(YRegisterTag, flagSlot);
            owner.LiteralOperand(missing);

            // Keep the first failure through the retry. The guard has read
            // the original option for the last time, freeing its Y slot.
            EnterCatch(flagSlot, retriedResult);
            owner.EmitConstant(alternative, 1);
            ReloadOutgoingY(sourceSlot, 0);
            EmitFrameInitialization(sourceSlot, size);
            var retryAt = EmitBranchCall(second with { Module = retryModule }, firstAt);
            EndCatch(flagSlot, retriedResult);
            owner.Op(IsList, LabelTag, giveUp);
            owner.Operand(XRegisterTag, 0);
            EmitTailLocal(retriedDone, 1, size);
            Abort(
                giveUp,
                onRetry,
                resultSlot,
                retryAt
            );
            Abort(
                reject,
                onReject,
                resultSlot,
                firstAt
            );
            Abort(
                badResult,
                onBad,
                sourceSlot,
                readAt
            );
            Abort(
                failedRead,
                onFailure,
                resultSlot,
                readAt
            );
            Abort(
                other,
                onOther,
                sourceSlot,
                readAt
            );
            Mark(invalid);
            if (CaseSourceLocation(inspect) is { } where)
            {
                owner.EmitLine(where);
            }

            owner.Op(CaseEnd, YRegisterTag, resultSlot);

            return true;

            int? Success(Clause arm, Erlang.Pattern.Variable[] bound)
            {
                if (arm is not
                    {
                        Guard: { } guard, Patterns: [Erlang.Pattern.Variable result], Body: Expr.Call process
                    }
                    || !DistinctBindings([.. bound, result]) || !IsDirectStateBif(guard, AutoImportNames.IsList, result.Name)
                    || !MatchesVariables(process.Arguments, result) || !HasOrdinaryClosedTryTarget(process))
                {
                    return null;
                }

                return entries[(process.Function, 1)];
            }

            void Dispatch(
                int slot,
                int payload,
                int miss,
                (Atom Key, int Label) a,
                (Atom Key, int Label) b
            )
            {
                EmitTupleShapeTest(
                    YRegisterTag,
                    slot,
                    2,
                    miss
                );
                EmitSavedRecordField(slot, 0, 0);
                owner.Op(GetTupleElement, YRegisterTag, slot);
                owner.Operand(BeamWire.UnsignedTag, 1);
                owner.Operand(YRegisterTag, payload);
                EmitAtomMatrixSelection(0, miss, new[] { a, b }.OrderBy(item => item.Key, AtomDispatchOrder));
            }

            void Abort(
                int label,
                ReportedTransfer transfer,
                int slot,
                BeamSourceLocation previous
            )
            {
                Mark(label);
                ReloadOutgoingY(retained, 0);
                if (slot != sourceSlot)
                {
                    owner.MoveRegister(
                        YRegisterTag,
                        slot,
                        YRegisterTag,
                        sourceSlot
                    );
                }

                EmitRangeTrim(size - 1, 1);
                var reportAt = EmitBranchCall(transfer.Report, previous);
                if (transfer.Tag is { } tag)
                {
                    EmitOwnedRecordHeap(3, 0);
                    owner.EmitTupleHeader(XRegisterTag, 2);
                    owner.LiteralOperand(tag);
                    owner.Operand(YRegisterTag, 0);
                }
                else
                {
                    ReloadOutgoingY(0, 0);
                }

                EmitBranchTail(transfer.Transfer, 1, reportAt);
            }
        }
    }
}
