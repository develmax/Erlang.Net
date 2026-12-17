using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private void EmitMailboxArityScan(
            int loop,
            int wait,
            int reject,
            int pair,
            int triple
        )
        {
            Mark(loop);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleArityDispatch(reject, [(2, pair), (3, triple)]);
        }

        private void EmitMailboxFields(int width, bool keepMessage = false)
        {
            for (int i = 0; i < width; i++)
            {
                owner.EmitTuplePart(0, i, i + 1 == width && !keepMessage ? 0 : i + 1);
            }
        }

        private void EmitLiteralWaitTimeout(int loop, int wait, Term timeout)
        {
            Mark(wait);
            owner.Op(WaitTimeout, LabelTag, loop);
            owner.LiteralOperand(timeout);
            owner.instructions.WriteByte(ReceiveTimeout);
        }

        private bool HasSpawnedReplySource(FunctionDefinition function) =>
            HasOnlyLocalCalls(
                function,
                1,
                (caller, site) =>
            {
                if (site.Arguments[0] is not Expr.Variable sender || sender.Name == VariableScopeNames.Wildcard)
                {
                    return false;
                }
                foreach (var clause in caller.Clauses)
                {
                    if (!HasUnshadowedInvocation(clause, site))
                    {
                        continue;
                    }

                    // A spawn binding in another case alternative cannot
                    // prove the type of this invocation's correlation key.
                    foreach (var sequence in LocalFunctionEntries.Walk(clause.Body).OfType<Expr.Sequence>())
                    {
                        int index = Array.FindIndex(sequence.Items.ToArray(),
                            step => LocalFunctionEntries.Walk(step).Any(expr => ReferenceEquals(expr, site)));
                        if (index > 0 && sequence.Items.Take(index).Any(step => step is Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable assigned,
                                Value: Expr.Call
                                {
                                    Function: AutoImportNames.Spawn or AutoImportNames.SpawnLink,
                                    DynamicRemote: false, Arguments.Count: 1 or 3
                                } launch
                            } && sender.Name == assigned.Name && owner.ResolvesErlangBif(launch)))
                        {
                            return true;
                        }
                    }
                }

                return false;
            }
            );

        private bool TryEmitProjectedMailboxReplies(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || !owner.ReceiveOptimizationEnabled || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable expected],
                        Body: Expr.Receive { After: null, Timeout: null, Clauses: [_, _, _, ..] and var rows }
                    }] || IsWildcard(expected) || rows.Any(row => row.Guard is not null))
            {
                return false;
            }

            if (rows is [
                {
                    Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable from, var closed] }],
                    Body: Expr.Literal done
                },
                {
                    Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                        Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable key, Erlang.Pattern.Literal retry
                    ]
                    }], Body: Expr.Call { Module: null, DynamicRemote: false } recur
                },
                {
                    Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                        Erlang.Pattern.Literal other, Erlang.Pattern.Variable source, Erlang.Pattern.Variable reason
                    ]
                    }],
                    Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom failed }, Expr.Variable returned] }
                }]
                && DistinctBindings(expected, reason) && from.Name == expected.Name && key.Name == expected.Name
                && source.Name == expected.Name && reason.Name == returned.Name && tag.Equals(other.Value)
                && recur.Function == function.Name && MatchesVariables(recur.Arguments, expected)
                && ReadClosedPattern(closed) is { } response)
            {
                int scan = Label();
                int triple = Label();
                int error = Label();
                int pair = Label();
                int skip = Label();
                int suspended = Label();
                EmitFrameAllocation(1, 1);
                SaveOutgoingX(0, 0);
                EmitMailboxArityScan(
                    scan,
                    suspended,
                    skip,
                    pair,
                    triple
                );
                Mark(triple);
                EmitMailboxFields(3);
                owner.EmitAtomTest(1, tag.Name, skip);
                EmitColumnComparison(0, retry.Value, error);
                EmitReceiveCompare(
                    2,
                    0,
                    skip,
                    false
                );
                owner.instructions.WriteByte(RemoveMessage);
                ReloadOutgoingY(0, 0);
                EmitProtectedProjectionTail(recur, 1, location);
                Mark(error);
                EmitReceiveCompare(
                    2,
                    0,
                    skip,
                    false
                );
                EmitOwnedRecordHeap(3, 1);
                owner.instructions.WriteByte(RemoveMessage);
                EmitResultWrapper(failed, XRegisterTag, 0);
                owner.EmitFrameReturn(1);
                Mark(pair);
                EmitMailboxFields(2);
                EmitColumnComparison(0, response, skip);
                EmitReceiveCompare(
                    1,
                    0,
                    skip,
                    false
                );
                owner.instructions.WriteByte(RemoveMessage);
                owner.EmitConstant(done.Value, 0);
                owner.EmitFrameReturn(1);
                EmitWaitEdges(scan, skip, suspended);

                return true;
            }

            if (rows[^1] is not
                {
                    Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable status, Erlang.Pattern.Variable peer] }],
                    Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom wrapper }, Expr.Variable output] }
                } || !DistinctBindings(expected, status) || status.Name != output.Name || peer.Name != expected.Name)
            {
                return false;
            }

            var cases = new SortedDictionary<Atom, Term?>(MapKeyOrder);
            foreach (var row in rows.SkipLast(1))
            {
                if (row.Patterns is not [var shape])
                {
                    return false;
                }

                Erlang.Pattern.Variable? whole = null;
                if (shape is AliasPattern alias
                    && (!TryReadPatternAlias(alias, out whole, out shape) || !DistinctBindings(expected, whole)))
                {
                    return false;
                }
                if (shape is not Erlang.Pattern.Tuple
                    {
                        Items: [
                    Erlang.Pattern.Literal { Value: Atom kind }, Erlang.Pattern.Variable matched
                ]
                    } || matched.Name != expected.Name || cases.ContainsKey(kind))
                {
                    return false;
                }

                if (row.Body is Expr.Variable value && value.Name == whole?.Name)
                {
                    cases.Add(kind, null);
                }
                else if (TryFoldSourceConstant(row.Body, out var literal))
                {
                    cases.Add(kind, literal);
                }
                else
                {
                    return false;
                }
            }

            bool pid = HasSpawnedReplySource(function);
            int loop = Label();
            var labels = cases.Reverse().Select(arm => (arm.Key, arm.Value, Target: Label())).ToArray();
            int fallback = Label();
            int reject = Label();
            int wait = Label();
            EmitFrameAllocation(1, 1);
            SaveOutgoingX(0, 0);
            Mark(loop);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            EmitTupleArityGuard(0, 2, reject);
            EmitMailboxFields(2, keepMessage: true);
            owner.EmitMembershipSelect(1, fallback, labels.Reverse().Select(arm => ((Term)arm.Key, arm.Target)));
            foreach (var arm in labels)
            {
                Mark(arm.Target);
                MatchPeer();
                owner.instructions.WriteByte(RemoveMessage);
                if (arm.Value is not null)
                {
                    owner.EmitConstant(arm.Value, 0);
                }
                owner.EmitFrameReturn(1);
            }

            Mark(fallback);
            MatchPeer();
            EmitOwnedRecordHeap(3, 2);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(RemoveMessage);
            EmitResultWrapper(wrapper, XRegisterTag, 0);
            owner.EmitFrameReturn(1);
            EmitWaitEdges(loop, reject, wait);

            return true;

            void MatchPeer()
            {
                if (!pid)
                {
                    EmitReceiveCompare(
                        2,
                        0,
                        reject,
                        false
                    );

                    return;
                }

                owner.Op(ExactEqualTest, LabelTag, reject);
                owner.Operand(XRegisterTag, 2);
                owner.EmitTypedRegister(0, PidTypeBits, registerTag: YRegisterTag);
            }
        }
    }
}
