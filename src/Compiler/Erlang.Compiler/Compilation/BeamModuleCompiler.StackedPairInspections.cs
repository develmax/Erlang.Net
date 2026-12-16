using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record PairInspection(
            Expr.Call Read,
            Atom Tag,
            Erlang.Pattern.Variable Value,
            Expr Body,
            Clause Otherwise
        );

        private PairInspection? ReadPairInspection(Expr expression, HashSet<string> bound, bool allowGuardedAlternative = false)
        {
            if (expression is not Expr.Case
                {
                    Value: Expr.Call read,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable field] }],
                        Body: var success
                    },
                    var other
                    ]
                }
                || !allowGuardedAlternative && other.Guard is not null
                || !TryResolveOrdinaryCallTarget(read, out var module) || !BindOnce(bound, field))
            {
                return null;
            }

            return new(
                read with { Module = module },
                tag,
                field,
                success,
                other
            );
        }

        // An unchecked pair projection requires the complete set of visible
        // return tags to be covered, including exceptional-to-value branches.
        private (Atom Tag, Erlang.Pattern.Variable Field, Expr Body)? ReadOtherPair(PairInspection check, HashSet<string> bound)
        {
            if (check.Otherwise is not
                {
                    Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable field] }],
                    Body: var body
                }
                || !BindOnce(bound, field) || check.Tag.Equals(tag) || !HasOrdinaryClosedTryTarget(check.Read)
                || !HasFixedTupleCallResult(check.Read, 2)
                || !localFunctions[(check.Read.Function, check.Read.Arguments.Count)].Clauses.All(row => Covered(row.Body)))
            {
                return null;
            }

            return (tag, field, body);

            bool Covered(Expr expression) => expression switch
            {
                Expr.Tuple { Items: [Expr.Literal { Value: Atom key }, _] } => key.Equals(check.Tag) || key.Equals(tag),
                Expr.Sequence { Items: [.., var last] } => Covered(last),
                Expr.Case choice => choice.Clauses.All(arm => Covered(arm.Body)),
                Expr.If conditional => conditional.Clauses.All(arm => Covered(arm.Body)),
                _ => false
            };
        }

        private void EmitPairInspectionBranch(Atom key, int target, int alternative)
        {
            owner.EmitTuplePart(0, 0, 1);
            EmitRangeProjection(0, 1, target);
            owner.EmitAtomTest(1, key.Name, alternative);
        }

        private bool TryEmitStackedPairInspections(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity < 1 || function.Arity >= FirstReservedXRegister - 3
                || function.Clauses is not
                [
                {
                    Guard: null, Body: Expr.Sequence
                    {
                        Items: [Expr.Match { Pattern: Erlang.Pattern.Variable basis, Value: Expr.Call first }, var expression]
                    }
                } row
                ]
                || row.Patterns.Any(p => p is not Erlang.Pattern.Variable)
                || !DistinctBindings([.. row.Patterns.Cast<Erlang.Pattern.Variable>(), basis]))
            {
                return false;
            }

            var parameters = row.Patterns.Cast<Erlang.Pattern.Variable>().Select(p => p.Name).ToArray();
            var bound = parameters.Append(basis.Name).ToHashSet(StringComparer.Ordinal);
            if (ReadEntryCall(first, parameters) is not { Moves.Count: 0 } start
                || ReadPairInspection(expression, bound) is not { } acquire
                || ReadEntryCall(acquire.Read, [basis.Name]) is not { Moves.Count: 0 } open
                || acquire.Otherwise.Patterns is not [Erlang.Pattern.Variable a] || !Unused(a)
                || ReadFailure(acquire.Otherwise.Body) is not { } failed
                || ReadPairInspection(acquire.Body, bound) is not { } inspect
                || ReadEntryCall(inspect.Read, [], [VariableScopeNames.Wildcard, acquire.Value.Name]) is not { } consume
                || inspect.Otherwise.Patterns is not [Erlang.Pattern.Variable b] || !Unused(b)
                || ReadRelease(inspect.Otherwise.Body, acquire.Value) is not { } shortRead
                || ReadFailure(shortRead.Body) is not { } shortResult
                || inspect.Body is not Expr.Case
                {
                    Value: Expr.Call check, Clauses: [
                    { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom rejected }], Body: var mismatch },
                    { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: var confirmed }
                    ]
                }
                || !IsWildcard(other) || !MatchesVariables(check.Arguments, inspect.Value)
                || !TryResolveOrdinaryCallTarget(check, out var cm) || ReadRelease(mismatch, acquire.Value) is not { } invalid
                || ReadFailure(invalid.Body) is not { } mismatchResult
                || ReadPairInspection(confirmed, bound) is not { } meta || !MatchesVariables(meta.Read.Arguments, basis)
                || ReadOtherPair(meta, bound) is not { } alternate
                || ReadRelease(alternate.Body, acquire.Value) is not { } release
                || release.Body is not Expr.Tuple
                {
                    Items: [
                        Expr.Literal { Value: Atom failureTag },
                        Expr.Tuple { Items: [Expr.Literal { Value: Atom detail }, Expr.Variable saved, Expr.Variable cause] }
                    ]
                }
                || saved.Name != basis.Name || cause.Name != alternate.Field.Name
                || meta.Body is not Expr.Sequence
                {
                    Items: [
                        Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable created, Value: Expr.RecordConstruction { Wildcard: null } state
                    },
                        Expr.Tuple { Items: [Expr.Literal { Value: Atom success }, Expr.Variable result] }
                    ]
                }
                || !BindOnce(bound, created) || result.Name != created.Name)
            {
                return false;
            }

            int size = function.Arity + 3;
            string[] slots = [meta.Value.Name, acquire.Value.Name, basis.Name, .. parameters.Reverse()];
            var values = new List<Action>();
            foreach (var field in RecordExpressions.Create(state).Items)
            {
                if (field is Expr.Variable variable && Array.IndexOf(slots, variable.Name) is int index && index >= 0)
                {
                    values.Add(() => owner.Operand(YRegisterTag, index));
                }
                else if (AttributeLiteral.TryNormalizeConstant(field, out var constant))
                {
                    values.Add(() => owner.LiteralOperand(constant));
                }
                else
                {
                    return false;
                }
            }

            int accepted = Label();
            int failure = Label();
            int incomplete = Label();
            int missing = Label();
            EmitBranchFrame(function.Arity, 3);
            EmitEntryCall(start);
            SaveOutgoingX(0, 2);
            EmitEntryCall(open, CallLocation(first, location));
            var at = CallLocation(acquire.Read, location);
            owner.EmitRecordTest(
                missing,
                XRegisterTag,
                0,
                acquire.Tag,
                2
            );
            EmitRangeProjection(0, 1, 1);
            owner.EmitOrderedTailMoves(consume.Moves, consume.Constants, consume.SavedInputs);
            var inspected = EmitBranchCall(inspect.Read, at);
            owner.EmitRecordTest(
                incomplete,
                XRegisterTag,
                0,
                inspect.Tag,
                2
            );
            owner.EmitTuplePart(0, 1, 0);
            var checkedAt = EmitBranchCall(check with { Module = cm }, inspected);
            owner.EmitAtomTest(0, rejected.Name, accepted);
            EmitRejected(invalid.Release, checkedAt, mismatchResult);

            Mark(accepted);
            ReloadOutgoingY(2, 0);
            var readAt = EmitBranchCall(meta.Read, checkedAt);
            EmitPairInspectionBranch(meta.Tag, 0, failure);
            EmitOwnedRecordHeap(values.Count + 4, 0);
            owner.EmitTupleHeader(XRegisterTag, values.Count);
            foreach (var write in values)
            {
                write();
            }
            EmitWrappingPair(success, 0);
            owner.EmitFrameReturn(size);

            Mark(failure);
            ReloadOutgoingY(1, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                size - 1
            );
            if (size - 2 != 2)
            {
                owner.MoveRegister(
                    YRegisterTag,
                    2,
                    YRegisterTag,
                    size - 2
                );
            }
            EmitRangeTrim(size - 2, 2);
            EmitBranchCall(release.Release, readAt);
            EmitOwnedRecordHeap(7, 0);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(detail);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            EmitWrappingPair(failureTag, 0);
            owner.EmitFrameReturn(2);

            Mark(incomplete);
            EmitRejected(shortRead.Release, inspected, shortResult);
            Mark(missing);
            EmitFailure(failed, size, 2);

            return true;

            bool Unused(Erlang.Pattern.Variable variable) => IsWildcard(variable) || !bound.Contains(variable.Name);

            (Expr.Call Release, Expr Body)? ReadRelease(Expr expression, Erlang.Pattern.Variable resource)
            {
                if (expression is not Expr.Sequence { Items: [var action, var body] })
                {
                    return null;
                }
                if (action is Expr.Match binding && IsEffectWildcard(binding.Pattern))
                {
                    action = binding.Value;
                }

                return action is Expr.Call call && MatchesVariables(call.Arguments, resource)
                    && TryResolveOrdinaryCallTarget(call, out var target) ? (call with { Module = target }, body) : null;
            }

            (Atom Outer, Atom Inner)? ReadFailure(Expr expression) => expression is Expr.Tuple
            {
                Items: [
                    Expr.Literal { Value: Atom outer },
                    Expr.Tuple { Items: [Expr.Literal { Value: Atom inner }, Expr.Variable variable] }
                ]
            } && variable.Name == basis.Name ? (outer, inner) : null;

            void EmitRejected(Expr.Call cleanup, BeamSourceLocation previous, (Atom Outer, Atom Inner) pair)
            {
                ReloadOutgoingY(1, 0);
                owner.MoveRegister(
                    YRegisterTag,
                    2,
                    YRegisterTag,
                    size - 1
                );
                EmitRangeTrim(size - 1, 1);
                EmitBranchCall(cleanup, previous);
                EmitFailure(pair, 1, 0);
            }

            void EmitFailure((Atom Outer, Atom Inner) pair, int frame, int slot)
            {
                EmitOwnedRecordHeap(6, 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(pair.Inner);
                owner.Operand(YRegisterTag, slot);
                EmitWrappingPair(pair.Outer, 0);
                owner.EmitFrameReturn(frame);
            }
        }
    }
}
