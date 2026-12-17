using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record PrefixCallInputs(
            Expr.Call Call,
            Term[] Prefix,
            Erlang.Pattern.Variable Prepared,
            HashSet<string> Bound
        );

        // sys_core_fold:eval_append peels constant cons heads off the left
        // operand. Only the residual tail takes part in the ++ call. This
        // call can fail and must stay outside any handler for the consumer.
        private PrefixCallInputs? ReadPrefixCallInputs(
            Clause clause,
            Expr.Call call,
            Erlang.Pattern.Variable? suffix,
            Expr.Binary? append
        )
        {
            if (clause is not
                {
                    Guard: null, Patterns: [_, Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second]
                    }, Erlang.Pattern.Variable tail, ..],
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Match { Pattern: Erlang.Pattern.Variable prepared, Value: var value }, _]
                    }
                }
                || clause.Patterns.Skip(3).Any(parameter => parameter is not Erlang.Pattern.Variable)
                || !BindColumnCall(ref call))
            {
                return null;
            }

            if (suffix is not null)
            {
                if (append is not { Operator: ErlangOperators.Append, Right: Expr.Variable right }
                    || !ReferenceEquals(value, append) || right.Name != suffix.Name)
                {
                    return null;
                }

                value = append.Left;
            }

            var extra = clause.Patterns.Skip(3).Cast<Erlang.Pattern.Variable>().ToArray();
            Erlang.Pattern.Variable[] scope = [first, second, tail, prepared, .. extra];
            if (suffix is not null)
            {
                scope = [.. scope, suffix];
            }

            if (value is not Expr.List { Items: { Count: > 0 } items, Tail: Expr.Variable original }
                || original.Name != tail.Name || !DistinctBindings(scope)
                || !MatchesVariables(call.Arguments, [first, second, prepared, .. extra]))
            {
                return null;
            }

            var prefix = new Term[items.Count];
            for (int i = 0; i < prefix.Length; i++)
            {
                if (!TryFoldSourceConstant(items[i], out prefix[i]))
                {
                    return null;
                }
            }

            return new(
                call,
                prefix,
                prepared,
                scope.Select(item => item.Name).ToHashSet(StringComparer.Ordinal)
            );
        }

        private sealed record PrefixReply(Atom Tag, CaseTuplePlan Tuple);

        private bool TryEmitProtectedPrefixColumns(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity >= FirstReservedXRegister
                || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Literal { Value: Atom plain }, ..],
                    Body: Expr.Sequence
                    {
                        Items: [_, Expr.Try { After: null, Body: Expr.Call direct } attempt]
                    }
                } primary,
                {
                    Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom tagged }, Erlang.Pattern.Variable suffix]
                    }, ..],
                    Body: Expr.Sequence
                    {
                        Items: [
                                Expr.Match { Value: Expr.Binary append },
                                Expr.Case { Value: Expr.Catch { Operand: Expr.Call extended } } choice]
                    }
                } secondary]
                || ReadPrefixCallInputs(
                    primary,
                    direct,
                    null,
                    null
                ) is not { } basic
                || ReadPrefixCallInputs(
                    secondary,
                    extended,
                    suffix,
                    append
                ) is not { } joined
                || attempt.Catches is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom kind }, Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom tupleTag }, var ignored]
                        }, var trace]
                    }],
                    Body: var onTuple
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom same }, Erlang.Pattern.Literal { Value: Atom literal }, var stack]
                    }],
                    Body: var onLiteral
                }]
                || !IsEffectWildcard(ignored) || !IsEffectWildcard(trace) || !IsEffectWildcard(stack) || !kind.Equals(same)
                || ReadNestedFailure(onTuple, basic.Prepared.Name) is not { } tupleFailure
                || ReadNestedFailure(onLiteral, basic.Prepared.Name) is not { } atomFailure)
            {
                return false;
            }

            var directKeys = new SortedSet<Atom>(AtomDispatchOrder);
            foreach (var row in attempt.Clauses)
            {
                if (ReadUnchangedPair(row, basic.Bound) is not { } key || !directKeys.Add(key))
                {
                    return false;
                }
            }

            var joinedKeys = new SortedSet<Atom>(AtomDispatchOrder);
            PrefixReply? mapped = null;
            foreach (var row in choice.Clauses)
            {
                if (ReadUnchangedPair(row, joined.Bound) is { } key)
                {
                    if (!joinedKeys.Add(key))
                    {
                        return false;
                    }

                    continue;
                }

                if (mapped is not null || row is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable reason]
                        }],
                        Body: Expr.Tuple reply
                    }
                    || IsWildcard(reason) || joined.Bound.Contains(reason.Name) || !joinedKeys.Add(tag)
                    || ReadCaseTuple(reply, reason.Name, new()) is not { UsesSelector: true } plan)
                {
                    return false;
                }

                mapped = new(tag, plan);
            }

            if (directKeys.Count < 2 || joinedKeys.Count < 2 || mapped is null)
            {
                return false;
            }

            int alternative = Label();
            int invalidCase = Label();
            int invalidTry = Label();
            int caught = Label();
            int handler = Label();
            int scalar = Label();
            int propagate = Label();

            EmitProjectionTest(IsTuple, 0, alternative);
            EmitDetailRecordTest(
                0,
                2,
                tagged,
                failure,
                TupleTypeBits
            );
            owner.EmitTupleCheck(1, 2, failure);

            // Keep the aggregate unprojected across ++. The catch token
            // follows the aggregate and any live trailing arguments.
            int token = function.Arity - 2;
            int frame = token + 1;
            int pair = token - 1;
            EmitFrameAllocation(function.Arity, frame);
            EmitFrameInitialization(token, frame);
            for (int argument = function.Arity - 1; argument >= 3; argument--)
            {
                SaveOutgoingX(argument, function.Arity - argument - 1);
            }

            SaveOutgoingX(1, pair);
            owner.EmitTuplePart(0, 1, 1);
            owner.MoveToX0(XRegisterTag, 2);
            var last = location;
            owner.EmitArithmeticLine(append.SourceLine, ref last);
            EmitAppend();
            EmitOwnedRecordHeap(joined.Prefix.Length * ConsHeapWords, 1);
            EmitLiteralSpine(
                joined.Prefix,
                0,
                XRegisterTag,
                2
            );

            owner.Op(CatchEnter, YRegisterTag, token);
            owner.Operand(LabelTag, caught);
            owner.EmitTuplePart(
                pair,
                0,
                0,
                YRegisterTag
            );
            owner.EmitTuplePart(
                pair,
                1,
                1,
                YRegisterTag
            );
            for (int slot = 0; slot < pair; slot++)
            {
                ReloadOutgoingY(slot, function.Arity - slot - 1);
            }

            EmitFrameInitialization(0, token);
            EmitBranchCall(joined.Call, last);
            Mark(caught);
            owner.Op(CatchEnd, YRegisterTag, token);
            EmitPrefixReplies(
                joinedKeys,
                mapped,
                frame,
                invalidCase
            );

            // Here the constructed value is also read by the handler.
            // Build it directly in its stack slot, before entering try.
            Mark(alternative);
            owner.EmitAtomTest(0, plain.Name, failure);
            owner.EmitTupleCheck(1, 2, failure);
            EmitFrameAllocation(function.Arity, 2, basic.Prefix.Length * ConsHeapWords);
            EmitLiteralSpine(
                basic.Prefix,
                2,
                YRegisterTag,
                0
            );
            owner.Op(TryEnter, YRegisterTag, 1);
            owner.Operand(LabelTag, handler);
            owner.EmitTuplePart(1, 0, 0);
            owner.EmitTuplePart(1, 1, 1);
            ReloadOutgoingY(0, 2);
            var at = EmitBranchCall(basic.Call, location);
            owner.Op(TryEnd, YRegisterTag, 1);
            EmitPrefixReplies(
                directKeys,
                null,
                2,
                invalidTry
            );

            Mark(handler);
            EmitCaughtClass(1, kind, propagate);
            EmitProjectionTest(IsTuple, 1, scalar);
            EmitDetailRecordTest(
                1,
                2,
                tupleTag,
                propagate,
                TupleTypeBits
            );
            EmitNestedFailure(tupleFailure, 0, 2);
            Mark(scalar);
            owner.EmitAtomTest(1, literal.Name, propagate);
            EmitNestedFailure(atomFailure, 0, 2);
            EmitPropagatedCatch(propagate);

            EmitBinaryCaseFailure(choice, invalidCase, 0);
            Mark(invalidTry);
            owner.EmitLine(attempt.SourceLine > 0 ? new(attempt.PreprocessorFile ?? at.File, attempt.SourceLine) : at);
            owner.Op(TryCaseEnd, XRegisterTag, 0);

            return true;
        }

        private void EmitPrefixReplies(
            SortedSet<Atom> keys,
            PrefixReply? mapped,
            int frame,
            int invalid
        )
        {
            owner.EmitTupleCheck(0, 2, invalid);
            owner.EmitTuplePart(0, 0, 1);
            int identity = Label();
            int transform = mapped is null ? identity : Label();
            var arms = keys.Select(key => (key, Target: mapped is not null && key.Equals(mapped.Tag) ? transform : identity)).ToArray();
            EmitAtomMatrixSelection(1, invalid, arms);
            foreach (int target in arms.Select(item => item.Target).Distinct().Reverse())
            {
                Mark(target);
                if (mapped is not null && target == transform)
                {
                    EmitCaseTuple(mapped.Tuple, (1, 0));
                }

                owner.EmitFrameReturn(frame);
            }
        }

        private void EmitLiteralSpine(
            Term[] items,
            int tail,
            int destinationTag,
            int destination
        )
        {
            for (int index = items.Length - 1; index >= 0; index--)
            {
                owner.instructions.WriteByte(PutList);
                owner.LiteralOperand(items[index]);
                owner.Operand(XRegisterTag, tail);
                owner.Operand(index == 0 ? destinationTag : XRegisterTag, index == 0 ? destination : 0);
                tail = 0;
            }
        }
    }
}
