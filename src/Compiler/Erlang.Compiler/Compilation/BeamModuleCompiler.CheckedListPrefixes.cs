using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record PairedListPrefix(Integer First, Integer Second, Erlang.Pattern.Variable Tail);

        private static PairedListPrefix? ReadPairedListPrefix(Pattern pattern) =>
            pattern is Erlang.Pattern.List
            {
                Items: [Erlang.Pattern.Literal { Value: Integer first }, Erlang.Pattern.Literal { Value: Integer second }],
                Tail: Erlang.Pattern.Variable tail
            }
            && !IsWildcard(tail) ? new(first, second, tail) : null;

        private static bool IsSamePairedPrefix(PairedListPrefix left, PairedListPrefix right) =>
            left.First.Equals(right.First) && left.Second.Equals(right.Second);

        private (Expr.Call Raise, Term Reason)? ReadLiteralRejection(Expr body)
        {
            if (body is not Expr.Call { DynamicRemote: false, Arguments: [var reason] } call
                || !AttributeLiteral.TryNormalizeConstant(reason, out var constant)
                || ReadStackFreeThrow(call) is not { } raised)
            {
                return null;
            }

            return (raised, constant);
        }

        private void EmitLiteralRejection((Expr.Call Raise, Term Reason) rejection, BeamSourceLocation previous, int? slots = null)
        {
            owner.EmitConstant(rejection.Reason, 1);
            owner.EmitConstant(Nil.Value, 2);
            owner.EmitConstant(Term.A(ErlangExceptionClasses.Throw), 0);
            if (slots is int frame)
            {
                EmitPreparedFrameTail(new EntryCall(
                    rejection.Raise,
                    rejection.Raise.Module,
                    [],
                    []
                ), previous, frame);
            }
            else
            {
                EmitRegisterTailTarget(rejection.Raise, 3, previous);
            }
        }

        private sealed record CheckedPrefix(PairedListPrefix Prefix, Action Emit);

        private CheckedPrefix? ReadCheckedPrefix(Clause clause)
        {
            if (clause is not { Guard: null, Patterns: [var pattern, Erlang.Pattern.Variable context, Erlang.Pattern.Variable source] }
                || ReadPairedListPrefix(pattern) is not { } prefix || !DistinctBindings(prefix.Tail, context, source)
                || ReadPairInspection(clause.Body, new(StringComparer.Ordinal) { prefix.Tail.Name, context.Name, source.Name }) is not
                {
                    Body: Expr.Tuple
                    {
                        Items: [
                            Expr.Tuple { Items: [Expr.Literal result, Expr.Variable saved, Expr.Variable field] },
                            Expr.Variable tail
                        ]
                    },
                    Otherwise:
                    {
                        Patterns: [Erlang.Pattern.Literal { Value: Atom atom }],
                        Body: Expr.Call
                        {
                            DynamicRemote: false, Arguments: [Expr.Tuple
                            {
                                Items: [
                                Expr.Literal { Value: Atom outer },
                                Expr.Tuple { Items: [Expr.Literal { Value: Atom inner }, var convert] }
                            ]
                            }]
                        } thrown
                    }
                } plan
                || !MatchesVariables(plan.Read.Arguments, source) || !HasOrdinaryClosedTryTarget(plan.Read)
                || !HasOnlyProjectionOutcomes(plan.Read, [atom], [plan.Tag])
                || saved.Name != context.Name || field.Name != plan.Value.Name || tail.Name != prefix.Tail.Name
                || ReadProjectionChain(convert, source.Name) is not { } chain
                || ReadStackFreeThrow(thrown) is not { } raise)
            {
                return null;
            }

            return new(
                prefix,
                () =>
            {
                int invalid = Label();
                EmitFrameAllocation(6, 3);
                SaveOutgoingX(5, 0);
                SaveOutgoingX(2, 1);
                SaveOutgoingX(1, 2);
                owner.MoveToX0(XRegisterTag, 2);
                var at = EmitBranchCall(plan.Read, location);
                EmitAtomOrPairCheck(invalid);
                EmitOwnedRecordHeap(7, 1);
                owner.EmitTuplePart(0, 1, 0);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(result.Value);
                owner.Operand(YRegisterTag, 2);
                owner.Operand(XRegisterTag, 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(YRegisterTag, 0);
                owner.EmitFrameReturn(3);

                Mark(invalid);
                ReloadOutgoingY(1, 0);
                EmitRangeTrim(3, 0);
                at = EmitProjectionChain(chain, at);
                EmitOwnedRecordHeap(6, 1);
                EmitWrappingPair(inner, 0);
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.LiteralOperand(outer);
                owner.Operand(XRegisterTag, 0);
                owner.EmitConstant(Nil.Value, 2);
                owner.EmitConstant(Term.A(ErlangExceptionClasses.Throw), 0);
                EmitPreparedFrameTail(new EntryCall(
                    raise,
                    raise.Module,
                    [],
                    []
                ), at, 0);
            }
            );
        }

        private bool TryEmitCallPrefixSuffix(FunctionDefinition function)
        {
            if (!owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled || owner.OnLoadFunction is not null
                || recursiveClosure is { SelfName: not null } or { GuardFailure: not null }
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: var arguments,
                        Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match
                            {
                                Pattern: Erlang.Pattern.List
                                {
                                    Items: { Count: > 0 } prefix,
                                    Tail: Erlang.Pattern.Variable suffix
                                },
                                Value: Expr.Call call
                            } match,
                            Expr.Variable result]
                        }
                    }]
                || result.Name != suffix.Name || arguments.Any(arg => arg is not Erlang.Pattern.Variable)
                || prefix.Any(item => item is not Erlang.Pattern.Literal { Value: Atom or Integer }))
            {
                return false;
            }

            var inputs = arguments.Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings([.. inputs, suffix])
                || ReadEntryCall(call, inputs.Select(input => input.Name).ToArray()) is not { } entry)
            {
                return false;
            }

            // Only the return address crosses the call. Keep its result in X0 for
            // every badmatch edge, including a mismatch on the final head.
            int failed = Label();
            owner.Op(Allocate, BeamWire.UnsignedTag, 0);
            owner.Operand(BeamWire.UnsignedTag, function.Arity);
            EmitEntryCall(entry);
            int list = 0;
            foreach (Erlang.Pattern.Literal head in prefix)
            {
                owner.EmitNonemptyList(list, failed);
                owner.EmitListParts(
                    list,
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    2
                );
                EmitGuardedResultEquality(1, head.Value, failed);
                list = 2;
            }

            owner.MoveRegister(
                XRegisterTag,
                list,
                XRegisterTag,
                0
            );
            owner.EmitFrameReturn();
            EmitBinaryDetailBadMatch(failed, match, call);

            return true;
        }

        private bool TryEmitCheckedListPrefixes(FunctionDefinition function, int failure)
        {
            if (TryEmitCallPrefixSuffix(function))
            {
                return true;
            }

            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                _, _, ..,
                {
                    Guard: null,
                    Patterns: [
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail },
                        Erlang.Pattern.Variable context, Erlang.Pattern.Variable source
                    ],
                    Body: Expr.Call { Arguments: [Expr.Variable remainder, Expr.Variable saved, var push] } step
                },
                { Guard: null, Patterns: [var end, var unused, var ignored], Body: var rejection }
            ]
                || !DistinctBindings(
                    head,
                    tail,
                    context,
                    source
                ) || remainder.Name != tail.Name || saved.Name != context.Name
                || !HasOrdinaryClosedTryTarget(step) || step.Function != function.Name || !RebuildsListCell(push, head, source)
                || !IsEmptyListPattern(end) || !IsEffectWildcard(unused) || !IsEffectWildcard(ignored)
                || ReadLiteralRejection(rejection) is not { } error)
            {
                return false;
            }

            var arms = new List<CheckedPrefix>();
            var seen = new HashSet<Term>();
            foreach (var row in function.Clauses.Take(function.Clauses.Count - 2))
            {
                if (ReadCheckedPrefix(row) is not { } arm || !seen.Add(arm.Prefix.Second)
                    || arms.Count > 0 && !arms[0].Prefix.First.Equals(arm.Prefix.First))
                {
                    return false;
                }
                arms.Add(arm);
            }

            int fallback = Label();
            int nil = Label();
            var cases = arms.OrderByDescending(arm => arm.Prefix.Second.Value).Select(arm => (Arm: arm, Target: Label())).ToArray();
            owner.EmitNonemptyList(0, nil);
            owner.EmitListParts(
                0,
                XRegisterTag,
                3,
                XRegisterTag,
                0
            );
            owner.Op(ExactEqualTest, LabelTag, fallback);
            owner.Operand(XRegisterTag, 3);
            owner.LiteralOperand(arms[0].Prefix.First);
            owner.EmitNonemptyList(0, fallback);
            owner.EmitListParts(
                0,
                XRegisterTag,
                4,
                XRegisterTag,
                5
            );
            owner.EmitMembershipSelect(4, fallback, cases.Reverse().Select(c => ((Term)c.Arm.Prefix.Second, c.Target)));
            foreach (var (arm, target) in cases)
            {
                Mark(target);
                arm.Emit();
            }

            Mark(fallback);
            EmitOwnedRecordHeap(2, 4);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 3), 2, 2);
            EmitRegisterTailTarget(step, 3);

            Mark(nil);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            EmitLiteralRejection(error, location);

            return true;
        }
    }
}
