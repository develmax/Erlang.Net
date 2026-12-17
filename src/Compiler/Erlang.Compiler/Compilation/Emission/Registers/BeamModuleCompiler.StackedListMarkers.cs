using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record NestedMarker(
            PairedListPrefix Prefix,
            Expr.Binary Adjust,
            Integer Delta,
            Expr.Call Tail
        );

        private NestedMarker? ReadNestedMarker(FunctionDefinition function, Clause row)
        {
            if (row is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable ownerInput, var pattern, Erlang.Pattern.Variable context, Erlang.Pattern.Variable count],
                    Body: Expr.Call
                    {
                        Arguments: [
                        Expr.Variable saved, Expr.Variable remainder, Expr.Variable current,
                        Expr.Binary
                        {
                            Operator: ErlangOperators.Plus or ErlangOperators.Minus,
                            Left: Expr.Variable previous, Right: Expr.Literal { Value: Integer delta }
                        } update
                    ]
                    } recur
                }
                || ReadPairedListPrefix(pattern) is not { } prefix || !DistinctBindings(
                    ownerInput,
                    prefix.Tail,
                    context,
                    count
                )
                || ownerInput.Name != saved.Name || prefix.Tail.Name != remainder.Name
                || context.Name != current.Name || count.Name != previous.Name
                || recur.Function != function.Name || !HasOrdinaryClosedTryTarget(recur))
            {
                return null;
            }

            return new(
                prefix,
                update,
                delta,
                recur
            );
        }

        private sealed record MarkerRefill(
            Expr.Call Read,
            Term Input,
            Atom End,
            (Expr.Call Raise, Term Reason) Error,
            Expr.Binary Adjust,
            Integer Delta,
            Expr.Call Tail
        );

        private MarkerRefill? ReadMarkerRefill(FunctionDefinition function, Clause row)
        {
            if (row is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable ownerInput, var empty, Erlang.Pattern.Variable context, Erlang.Pattern.Variable count],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable from, Expr.Literal input] } read,
                        Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom end }], Body: var fail },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Variable fresh],
                            Body: Expr.Call
                            {
                                Arguments: [
                                    Expr.Variable saved, Expr.Variable line,
                                    Expr.Binary
                                {
                                    Operator: ErlangOperators.Plus, Left: Expr.Variable prior, Right: Expr.Literal { Value: Integer delta }
                                } update, Expr.Variable previous
                                ]
                            } recur
                        }
                        ]
                    }
                }
                || !IsEmptyListPattern(empty) || !DistinctBindings(
                    ownerInput,
                    context,
                    count,
                    fresh
                )
                || !TryResolveOrdinaryCallTarget(read, out var module) || !HasOrdinaryClosedTryTarget(recur)
                || ownerInput.Name != from.Name || ownerInput.Name != saved.Name || line.Name != fresh.Name
                || context.Name != prior.Name || count.Name != previous.Name || recur.Function != function.Name
                || delta.Value.Sign < 0 || ReadLiteralRejection(fail) is not { } rejection)
            {
                return null;
            }

            return new(
                read with { Module = module },
                input.Value,
                end,
                rejection,
                update,
                delta,
                recur
            );
        }

        private long? ReadMarkerContextFloor(FunctionDefinition function, HashSet<Expr.Call> edges)
        {
            long? minimum = null;
            bool closed = HasOnlyLocalCalls(
                function,
                4,
                (caller, site) =>
            {
                if (edges.Contains(site))
                {
                    return true;
                }
                if (site.Arguments[3] is not Expr.Literal { Value: Integer } || ReferenceEquals(caller, function)
                    || owner.IsDeclaredNative((caller.Name, caller.Arity)))
                {
                    return false;
                }

                long? start = site.Arguments[2] is Expr.Literal { Value: Integer n }
                    ? TermOrderLowerBound(n)
                    : ReadPlannedCursorFloor(caller, site);
                if (!start.HasValue)
                {
                    return false;
                }
                minimum = minimum is long previous ? Math.Min(previous, start.Value) : start.Value;

                return true;
            }
            );

            return closed ? minimum : null;
        }

        private bool TryEmitStackedListMarkers(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                var first,
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Variable unused, var stop, Erlang.Pattern.Variable state, Erlang.Pattern.Literal { Value: Integer terminal }],
                    Body: Expr.Tuple { Items: [Expr.Variable actual, Expr.Variable rest] }
                },
                _, _, ..,
                {
                    Guard: null,
                    Patterns: [
                        Erlang.Pattern.Variable ownerInput, Erlang.Pattern.List { Items: [var ignored], Tail: Erlang.Pattern.Variable tail },
                        Erlang.Pattern.Variable context, Erlang.Pattern.Variable count
                    ],
                    Body: Expr.Call step
                }
            ]
                || ReadMarkerRefill(function, first) is not { } refill
                || ReadPairedListPrefix(stop) is not { } close || !DistinctBindings(state, close.Tail)
                || (!IsWildcard(unused) && !DistinctBindings(unused, state, close.Tail))
                || actual.Name != state.Name || rest.Name != close.Tail.Name
                || !IsEffectWildcard(ignored) || !DistinctBindings(
                    ownerInput,
                    tail,
                    context,
                    count
                )
                || !HasOrdinaryClosedTryTarget(step) || step.Function != function.Name
                || !MatchesVariables(
                    step.Arguments,
                    ownerInput,
                    tail,
                    context,
                    count
                ))
            {
                return false;
            }

            var edges = new HashSet<Expr.Call>(ReferenceEqualityComparer.Instance) { refill.Tail, step };
            var arms = new List<NestedMarker>();
            var seen = new HashSet<Term>();
            foreach (var row in function.Clauses.Skip(2).Take(function.Clauses.Count - 3))
            {
                if (ReadNestedMarker(function, row) is not { } marker || !seen.Add(marker.Prefix.First))
                {
                    return false;
                }
                arms.Add(marker);
                edges.Add(marker.Tail);
            }
            if (!IsSamePairedPrefix(arms[0].Prefix, close) || ReadMarkerContextFloor(function, edges) is not long floor)
            {
                return false;
            }

            int skip = Label();
            int nil = Label();
            var cases = arms.OrderByDescending(a => a.Prefix.First.Value).Select(a => (Arm: a, Target: Label())).ToArray();
            owner.EmitNonemptyList(1, nil);
            owner.EmitListParts(
                1,
                XRegisterTag,
                4,
                XRegisterTag,
                1
            );
            owner.EmitMembershipSelect(4, skip, cases.Reverse().Select(c => ((Term)c.Arm.Prefix.First, c.Target)));
            foreach (var (arm, target) in cases)
            {
                Mark(target);
                owner.EmitNonemptyList(1, skip);
                owner.EmitListParts(
                    1,
                    XRegisterTag,
                    4,
                    XRegisterTag,
                    5
                );
                owner.Op(ExactEqualTest, LabelTag, skip);
                owner.Operand(XRegisterTag, 4);
                owner.LiteralOperand(arm.Prefix.Second);
                if (ReferenceEquals(arm, arms[0]))
                {
                    int nested = Label();
                    owner.Op(ExactEqualTest, LabelTag, nested);
                    owner.EmitTypedRegister(3, IntegerTypeBits);
                    owner.LiteralOperand(terminal);
                    EmitOwnedRecordHeap(3, 6);
                    owner.EmitTupleHeader(XRegisterTag, 2);
                    owner.Operand(XRegisterTag, 2);
                    owner.Operand(XRegisterTag, 5);
                    owner.instructions.WriteByte(Return);
                    Mark(nested);
                }

                var at = location;
                EmitAccumulatorOperation(
                    arm.Adjust,
                    6,
                    () =>
                {
                    owner.EmitTypedRegister(3, IntegerTypeBits);
                    owner.LiteralOperand(arm.Delta);
                },
                    3,
                    ref at
                );
                owner.MoveRegister(
                    XRegisterTag,
                    5,
                    XRegisterTag,
                    1
                );
                EmitRegisterTailTarget(arm.Tail, 4, at);
            }

            Mark(skip);
            EmitRegisterTailTarget(step, 4);
            Mark(nil);
            owner.EmitNilTest(XRegisterTag, 1, failure);
            EmitMarkerRefill(refill, floor);

            return true;
        }

        private void EmitMarkerRefill(MarkerRefill refill, long floor)
        {
            int resume = Label();
            EmitFrameAllocation(4, 3);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(0, 2);
            owner.EmitConstant(refill.Input, 1);
            var at = EmitBranchCall(refill.Read, location);
            owner.EmitAtomTest(0, refill.End.Name, resume);
            EmitLiteralRejection(refill.Error, at, 3);

            Mark(resume);
            EmitAccumulatorOperation(
                refill.Adjust,
                1,
                () =>
            {
                owner.EmitTypedRegister(
                    1,
                    IntegerTypeBits,
                    lower: floor,
                    registerTag: YRegisterTag
                );
                owner.LiteralOperand(refill.Delta);
            },
                2,
                ref at
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 3);
            ReloadOutgoingY(2, 0);
            EmitPreparedFrameTail(new EntryCall(
                refill.Tail,
                null,
                [],
                []
            ), at, 3);
        }
    }
}
