using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record DictionaryNotification(Expr.Call Call, Term Key, Term[] Parameters);

        private DictionaryNotification? ReadDictionaryNotification(Expr.Call call, Erlang.Pattern.Variable? payload)
        {
            if (call.Arguments is not [
                    Expr.Call { DynamicRemote: false, Function: AutoImportNames.Get, Arguments: [var key] } read,
                    _, .., var details]
                || !owner.ResolvesErlangBif(read) || !TryFoldSourceConstant(key, out var selector)
                || !BindActionCall(ref call) || call.Arguments.Count >= FirstReservedXRegister)
            {
                return null;
            }

            if (payload is null ? !IsNilExpression(details)
                : details is not Expr.List { Tail: null, Items: [Expr.Variable data] } || data.Name != payload.Name)
            {
                return null;
            }

            var constants = new List<Term>();
            foreach (var parameter in call.Arguments.Skip(1).SkipLast(1))
            {
                if (!TryFoldSourceConstant(parameter, out var value))
                {
                    return null;
                }

                constants.Add(value);
            }

            return new DictionaryNotification(call, selector, constants.ToArray());
        }

        private BeamSourceLocation EmitDictionaryNotification(DictionaryNotification plan, int? slot)
        {
            int last = plan.Parameters.Length + 1;
            owner.EmitDictionaryLookup(0, plan.Key);
            if (slot is int saved)
            {
                EmitFormatCons(
                    YRegisterTag,
                    saved,
                    null,
                    0,
                    last
                );
                for (int i = 1; i < plan.Parameters.Length; i++)
                {
                    owner.EmitConstant(plan.Parameters[i], i + 1);
                }
            }
            else
            {
                for (int i = plan.Parameters.Length - 1; i > 0; i--)
                {
                    owner.EmitConstant(plan.Parameters[i], i + 1);
                }

                owner.EmitConstant(Nil.Value, last);
            }

            owner.EmitConstant(plan.Parameters[0], 1);

            return EmitBranchCall(plan.Call, location);
        }

        private sealed record NotifiedFailure(
            DictionaryNotification Report,
            Expr.Call Follow,
            Term Parameter,
            Expr.Call Raise,
            Term Reason
        );

        private NotifiedFailure? ReadNotifiedFailure(Expr expression, Erlang.Pattern.Variable payload)
        {
            if (expression is not Expr.Sequence
                {
                    Items: [
                    Expr.Call report,
                    Expr.Call { Arguments: [var key, Expr.List { Tail: null, Items: [Expr.Variable data] }] } action,
                    Expr.Call { DynamicRemote: false, Function: AutoImportNames.Exit or AutoImportNames.Throw, Arguments: [var reason] } exit
                ]
                } || IsWildcard(payload) || payload.Name != data.Name || !owner.ResolvesErlangBif(exit)
                || !TryFoldSourceConstant(key, out var parameter) || !TryFoldSourceConstant(reason, out var result)
                || !BindActionCall(ref action) || ReadDictionaryNotification(report, payload) is not { } notification)
            {
                return null;
            }

            return new NotifiedFailure(
                notification,
                action,
                parameter,
                exit with
                {
                    Module = ErlangModuleNames.Module
                },
                result
            );
        }

        private bool TryEmitCapturedNotification(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [{ Patterns: [Erlang.Pattern.Variable input], Guard: null, Body: var body }]
                || IsWildcard(input))
            {
                return false;
            }

            Expr.Call? initial = null;
            if (body is Expr.Sequence { Items: [Expr.Call { Arguments.Count: 0 } prefix, var rest] })
            {
                if (!BindActionCall(ref prefix))
                {
                    return false;
                }

                initial = prefix;
                body = rest;
            }

            if (body is not Expr.Case
                {
                    Value: Expr.Catch { Operand: Expr.Call invoke },
                    Clauses: [
                    { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom accepted }], Body: var result },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                            Erlang.Pattern.Literal { Value: Atom error }, Erlang.Pattern.Variable reason
                        ]
                        }], Body: var tagged
                    },
                    { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: var unknown }
                    ]
                }
                || !DistinctBindings(input, reason) || !DistinctBindings(input, other)
                || !MatchesVariables(invoke.Arguments, input) || !BindActionCall(ref invoke)
                || !TryFoldSourceConstant(result, out var answer)
                || ReadNotifiedFailure(tagged, reason) is not { } detail
                || ReadNotifiedFailure(unknown, other) is not { } whole)
            {
                return false;
            }

            // The catch tag is dead at catch_end. Retain the complete
            // result there until the tagged projection is known to match.
            int slot = initial is null ? 0 : 1;
            int frame = slot + 1;
            int caught = Label();
            int scalar = Label();
            int fallback = Label();
            var previous = location;
            EmitFrameAllocation(1, frame);
            if (initial is not null)
            {
                EmitFrameInitialization(1, 2);
                SaveOutgoingX(0, 0);
                previous = EmitBranchCall(initial, previous);
            }

            owner.Op(CatchEnter, YRegisterTag, slot);
            owner.Operand(LabelTag, caught);
            if (initial is not null)
            {
                ReloadOutgoingY(0, 0);
                owner.InitStackSlot(0);
            }

            EmitBranchCall(invoke, previous);
            Mark(caught);
            owner.Op(CatchEnd, YRegisterTag, slot);
            SaveOutgoingX(0, slot);
            owner.Op(IsTuple, LabelTag, scalar);
            owner.Operand(YRegisterTag, slot);
            owner.Op(IsTaggedTuple, LabelTag, fallback);
            owner.EmitTypedRegister(slot, TupleTypeBits, registerTag: YRegisterTag);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.LiteralOperand(error);
            EmitOwnedRecordHeap(ConsHeapWords, 0);
            EmitSavedTuplePart(
                slot,
                1,
                YRegisterTag,
                slot
            );
            Fail(detail, true);
            Mark(scalar);
            owner.Op(ExactEqualTest, LabelTag, fallback);
            owner.Operand(YRegisterTag, slot);
            owner.LiteralOperand(accepted);
            owner.EmitConstant(answer, 0);
            owner.EmitFrameReturn(frame);
            Mark(fallback);
            EmitOwnedRecordHeap(ConsHeapWords, 0);
            Fail(whole, false);

            return true;

            void Fail(NotifiedFailure plan, bool projected)
            {
                var at = EmitDictionaryNotification(plan.Report, slot);
                EmitOwnedRecordHeap(ConsHeapWords, 0);
                EmitFormatCons(
                    YRegisterTag,
                    slot,
                    null,
                    0,
                    1
                );
                if (projected)
                {
                    EmitRangeTrim(frame, 0);
                }

                owner.EmitConstant(plan.Parameter, 0);
                at = EmitBranchCall(plan.Follow, at);
                owner.EmitConstant(plan.Reason, 0);
                EmitProtectedProjectionTail(plan.Raise, projected ? 0 : frame, at);
            }
        }
    }
}
