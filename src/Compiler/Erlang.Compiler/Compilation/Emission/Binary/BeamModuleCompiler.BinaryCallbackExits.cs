using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private void EmitCheckedBitContext(
            int source,
            int destination,
            int live,
            int miss
        )
        {
            owner.Op(StartBinaryMatch, LabelTag, miss);
            owner.Operand(XRegisterTag, source);
            owner.Operand(BeamWire.UnsignedTag, live);
            owner.Operand(XRegisterTag, destination);
        }

        private void EmitMatchedExceptionClass(
            int handler,
            int slot,
            Atom kind,
            int propagate
        )
        {
            Mark(handler);
            owner.Op(TryCase, YRegisterTag, slot);
            owner.EmitAtomTest(
                0,
                kind.Name,
                propagate,
                AtomTypeBits
            );
        }

        private void EmitUncaughtException(int propagate)
        {
            Mark(propagate);
            owner.Op(Raise, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
        }

        private bool TryEmitBinaryCallbackExits(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not
                [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable more, Erlang.Pattern.Variable callback, Erlang.Pattern.Variable input, Erlang.Pattern.Variable state],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable readInput, var options] } read,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom key }, AliasPattern bits] }],
                            Body: Expr.Apply
                            {
                                Arguments: [Expr.Tuple { Items: [Expr.Literal { Value: Atom first }, Expr.Call convert] }, _]
                            } chunk
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom done }],
                            Body: Expr.Try
                            {
                                Body: Expr.Call finish, After: null,
                                Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Variable output], Body: Expr.Apply
                                    {
                                        Arguments: [Expr.Tuple { Items: [Expr.Literal { Value: Atom second }, Expr.Variable passed] }, _]
                                    } completed
                                }
                                        ],
                                Catches: [
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                                        {
                                            Items: [Erlang.Pattern.Literal { Value: Atom kind }, var reason, var trace]
                                        }],
                                        Body: Expr.Apply { Arguments: [Expr.Literal failed, _] } aborted
                                    }
                                        ]
                            }
                        }
                            ]
                    } choice
                }
                ]
                || !TryReadPatternAlias(bits, out var data, out var shape) || !DistinctBindings(
                    more,
                    callback,
                    input,
                    state,
                    data
                )
                || !DistinctBindings(
                    more,
                    callback,
                    input,
                    state,
                    output
                )
                || shape is not BitPattern { Segments: [var prefix, var suffix] }
                || !IsUnsignedByte(prefix.Specification) || !IsEffectWildcard(prefix.Value)
                || ReadBinaryTailBinding(suffix) is not { } tail || !IsWildcard(tail)
                || !IsEffectWildcard(reason) || !IsEffectWildcard(trace) || readInput.Name != input.Name
                || !AttributeLiteral.TryNormalizeConstant(options, out var settings) || !TryResolveOrdinaryCallTarget(read, out var rm)
                || !MatchesVariables(convert.Arguments, state, data) || !TryResolveOrdinaryCallTarget(convert, out var cm)
                || !MatchesVariables(finish.Arguments, state) || !TryResolveOrdinaryCallTarget(finish, out var fm)
                || output.Name != passed.Name || !HasDirectCallbackArity(function, 1, 2)
                || new[] { chunk, completed, aborted }.Any(apply => apply.Function is not Expr.Variable v || v.Name != callback.Name
                    || apply.Arguments[1] is not Expr.Variable forwarded || forwarded.Name != more.Name))
            {
                return false;
            }

            int alternate = Label();
            int handler = Label();
            int propagate = Label();
            int invalid = Label();
            EmitFrameAllocation(4, 4);
            EmitFrameInitialization(3, 4);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(0, 2);
            owner.EmitConstant(settings, 1);
            owner.MoveToX0(XRegisterTag, 2);
            var at = EmitBranchCall(read with { Module = rm }, location);
            EmitCheckedPairSelector(key, alternate, invalid);
            owner.EmitTuplePart(0, 1, 1);
            EmitCheckedBitContext(
                1,
                2,
                2,
                invalid
            );
            EmitBinaryPrefixSuffix(
                2,
                invalid,
                BitSyntaxDefaults.BinaryUnit,
                null
            );

            // The alias stays in X1 while the match context is disposable.
            ReloadOutgoingY(0, 0);
            owner.MoveRegister(
                YRegisterTag,
                1,
                YRegisterTag,
                3
            );
            EmitRangeTrim(2, 2);
            var processed = EmitBranchCall(convert with { Module = cm }, at);
            EmitCallback(
                chunk,
                processed,
                first,
                2
            );

            Mark(alternate);
            owner.EmitAtomTest(0, done.Name, invalid);
            owner.Op(TryEnter, YRegisterTag, 3);
            owner.Operand(LabelTag, handler);
            ReloadOutgoingY(0, 0);
            owner.EmitSlotKills([0]);
            var finalized = EmitBranchCall(finish with { Module = fm }, at);
            owner.Op(TryEnd, YRegisterTag, 3);
            EmitCallback(
                completed,
                finalized,
                second,
                4
            );

            EmitMatchedExceptionClass(
                handler,
                3,
                kind,
                propagate
            );
            ReloadOutgoingY(1, 2);
            ReloadOutgoingY(2, 1);
            owner.EmitConstant(failed.Value, 0);
            EmitKnownCallback(aborted, finalized);
            owner.EmitFrameReturn(4);
            EmitUncaughtException(propagate);
            EmitBooleanCaseFailure(invalid, CaseSourceLocation(choice));

            return true;

            void EmitCallback(
                Expr.Apply apply,
                BeamSourceLocation previous,
                Atom tag,
                int frame
            )
            {
                EmitOwnedRecordHeap(3, 1);
                EmitWrappingPair(tag, 0);
                ReloadOutgoingY(1, 2);
                ReloadOutgoingY(frame == 2 ? 0 : 2, 1);
                EmitKnownCallback(apply, previous);
                owner.EmitFrameReturn(frame);
            }
        }
    }
}
