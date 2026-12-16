using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitRetainedLookupEffects(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Sequence
                        {
                            Items: [
                    Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable first, Value: Expr.Call
                                {
                                    Arguments: [
                        Expr.RecordAccess { Value: Expr.Variable source } data]
                                } seed
                            },
                    Expr.Match { Pattern: Erlang.Pattern.Variable second, Value: Expr.Call { Arguments.Count: 0 } acquire },
                    Expr.Call { Arguments: [Expr.Variable obj, Expr.Variable stamp, Expr.RecordAccess payload] } observe,
                    Expr.Match { Pattern: Erlang.Pattern.Variable third, Value: Expr.Call { Arguments: [Expr.RecordAccess config] } read },
                    Expr.Case
                            {
                                Value: Expr.Call { Arguments: [Expr.Literal key, Expr.RecordAccess d0] } lookup,
                                Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable code, _, Erlang.Pattern.Variable detail] } tuple],
                                    Body: Expr.Sequence
                                    {
                                        Items: [Expr.Call process, Expr.If { Clauses: [var condition, var otherwise] },
                                Expr.Tuple { Items: [Expr.Literal { Value: Atom result }, Expr.RecordAccess response] }]
                                    }
                                },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom missing }], Body: Expr.Case
                                    {
                                        Value: Expr.Call { Arguments: [Expr.Literal key2, Expr.RecordAccess d1] } fallback,
                                        Clauses: [
                                        {
                                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                                            {
                                                Items: [Erlang.Pattern.Literal { Value: Atom directTag },
                                    Erlang.Pattern.Variable a, Erlang.Pattern.Variable b]
                                            } directTuple],
                                            Body: Expr.Sequence { Items: [Expr.Call direct, var r1] }
                                        },
                                        {
                                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                                            {
                                                Items: [Erlang.Pattern.Literal { Value: Atom computedTag },
                                    Erlang.Pattern.Variable inner, _]
                                            } innerTuple],
                                            Body: Expr.Sequence
                                            {
                                                Items: [
                                        Expr.Match { Pattern: Erlang.Pattern.Variable provided, Value: Expr.Call provide },
                                        Expr.Match { Pattern: Erlang.Pattern.Variable derived, Value: Expr.Call derive },
                                        Expr.Call computed, var r2]
                                            }
                                        },
                                        {
                                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [_, Erlang.Pattern.Variable item] } shortTuple],
                                            Body: Expr.Sequence { Items: [Expr.Call measured, var r3] }
                                        },
                                        {
                                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom absent }],
                                            Body: Expr.Sequence { Items: [Expr.Call empty, var r4] }
                                        }]
                                    } nested
                                }]
                            } decision]
                        }
                    }]
                || input.Name != source.Name || obj.Name != input.Name || stamp.Name != second.Name || !SameRecord(config, data)
                || !SameField(payload, data) || !SameField(d0, data) || !SameField(d1, data) || !SameField(response, data)
                || !IsRecordReply(r1, result, data) || !IsRecordReply(r2, result, data) || !IsRecordReply(r3, result, data) || !IsRecordReply(r4, result, data)
                || !DistinctBindings(
                    input,
                    first,
                    second,
                    third,
                    code,
                    detail
                ) || directTag.Equals(computedTag)
                || !ValidTuple(tuple.Items) || !ValidTuple(directTuple.Items.Skip(1)) || !ValidTuple(innerTuple.Items.Skip(1).Concat([provided, derived]))
                || !ValidTuple(shortTuple.Items) || IsWildcard(item) || IsWildcard(a) || IsWildcard(b)
                || IsWildcard(inner) || IsWildcard(provided) || IsWildcard(derived)
                || condition is not
                {
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.GreaterOrEqual, Left: Expr.Variable checkedValue,
                        Right: Expr.Literal bound
                    }, Body: Expr.Call notify
                } || checkedValue.Name != code.Name
                || !MatchesVariables(
                    notify.Arguments,
                    input,
                    second,
                    detail
                )
                || otherwise is not { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: Expr.Literal }
                || ReadLookup(provide, inner) is not { } before || ReadLookup(derive, inner) is not { } after
                || !new[] { seed, acquire, observe, read, lookup, fallback, notify, process, direct, computed, measured, empty }
                    .All(call => TryResolveOrdinaryCallTarget(call, out _)))
                return false;

            var outer = new Dictionary<string, int>(StringComparer.Ordinal)
            {
                [input.Name] = 5,
                [first.Name] = 4,
                [second.Name] = 3,
                [third.Name] = 2
            };

            int slots = outer.Count + 2;
            var mainMoves = Plan(
                process,
                code.Name,
                null,
                null
            );
            var directMoves = Plan(
                direct,
                a.Name,
                null,
                b.Name
            );
            var computedMoves = Plan(
                computed,
                provided.Name,
                derived.Name,
                null
            );
            if (measured.Arguments.OfType<Expr.Call>().ToArray() is not [Expr.Call size] || !MatchesVariables(size.Arguments, item)
                || !TryResolveOrdinaryCallTarget(size, out _) && !(size.Function == AutoImportNames.IolistSize && owner.ResolvesErlangBif(size)))
                return false;

            var measuredMoves = Plan(
                measured,
                null,
                null,
                null,
                size
            );
            var emptyMoves = Plan(
                empty,
                null,
                null,
                null
            );
            if (mainMoves is null || directMoves is null || computedMoves is null || measuredMoves is null || emptyMoves is null)
                return false;

            int resume = Label();
            int more = Label();
            int tagged = Label();
            int calculate = Label();
            int forward = Label();
            int single = Label();
            int scalar = Label();
            int invalidSecondary = Label();
            int invalidPrimary = Label();
            int bad = Label();
            owner.EmitRecordTest(
                bad,
                XRegisterTag,
                0,
                Term.A(data.Name),
                data.Arity
            );
            EmitFrameAllocation(1, slots);
            EmitFrameInitialization(0, slots - 1);
            SaveOutgoingX(0, slots - 1);
            owner.EmitTuplePart(0, data.Index, 0);
            var at = EmitBranchCall(seed, location);
            SaveOutgoingX(0, outer[first.Name]);
            at = EmitBranchCall(acquire, at);
            owner.EmitTuplePart(
                slots - 1,
                data.Index,
                2,
                YRegisterTag
            );
            SaveOutgoingX(0, outer[second.Name]);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(slots - 1, 0);
            at = EmitBranchCall(observe, at);
            owner.EmitTuplePart(
                slots - 1,
                config.Index,
                0,
                YRegisterTag
            );
            at = EmitBranchCall(read, at);
            owner.EmitTuplePart(
                slots - 1,
                data.Index,
                1,
                YRegisterTag
            );
            SaveOutgoingX(0, outer[third.Name]);
            owner.EmitConstant(key.Value, 0);
            at = EmitBranchCall(lookup, at);
            EmitProjectionTest(IsTuple, 0, more);
            owner.Op(TestArity, LabelTag, invalidPrimary);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, tuple.Items.Count);
            SaveRequestField(0, 0, 1);
            SaveRequestField(0, 2, 0);
            mainMoves(false);
            var reported = EmitBranchCall(process, at);
            owner.Op(IsGreaterOrEqual, LabelTag, resume);
            owner.Operand(YRegisterTag, 1);
            owner.LiteralOperand(bound.Value);
            owner.EmitOrderedTailMoves(
                [],
                [],
                [(0, slots - 1), (1, outer[second.Name]), (2, 0)],
                [0, 1, outer[second.Name]]
            );
            EmitBranchCall(notify, reported);
            Mark(resume);
            Reply(slots);
            Mark(more);
            owner.EmitAtomTest(0, missing.Name, invalidPrimary);
            owner.EmitTuplePart(
                slots - 1,
                data.Index,
                1,
                YRegisterTag
            );
            owner.EmitConstant(key2.Value, 0);
            at = EmitBranchCall(fallback, at);
            EmitProjectionTest(IsTuple, 0, scalar);
            EmitTwoArities(
                shortTuple.Items.Count,
                single,
                directTuple.Items.Count,
                tagged,
                invalidSecondary
            );
            Mark(tagged);
            owner.EmitTuplePart(0, 0, 1);
            SaveRequestField(0, 1, 1);
            EmitTagPair(
                1,
                directTag,
                forward,
                computedTag,
                calculate,
                invalidSecondary
            );
            Mark(calculate);
            ReloadOutgoingY(1, 1);
            owner.EmitConstant(before.Default, 2);
            owner.EmitConstant(before.Key, 0);
            var current = EmitBranchCall(provide, at);
            ReloadOutgoingY(1, 1);
            SaveOutgoingX(0, 1);
            owner.EmitConstant(after.Default, 2);
            owner.EmitConstant(after.Key, 0);
            Complete(computedMoves, computed, EmitBranchCall(derive, current));
            Mark(forward);
            Complete(directMoves, direct, at);
            Mark(single);
            owner.EmitTuplePart(0, 1, 0);
            Complete(measuredMoves, measured, EmitBranchCall(size, at));
            Mark(scalar);
            owner.EmitAtomTest(0, absent.Name, invalidSecondary);
            Complete(emptyMoves, empty, at);
            Mark(invalidSecondary);
            EmitCaseEnd(CaseSourceLocation(nested));
            Mark(invalidPrimary);
            EmitCaseEnd(CaseSourceLocation(decision));
            EmitCheckedResultRecordFailure(bad, new BeamSourceLocation(data.PreprocessorFile ?? location.File, data.SourceLine));

            return true;

            bool ValidTuple(IEnumerable<Erlang.Pattern> fields)
            {
                var names = new HashSet<string>(StringComparer.Ordinal) { input.Name, first.Name, second.Name, third.Name };

                return fields.All(field => IsWildcard(field) || field is Erlang.Pattern.Variable v && names.Add(v.Name));
            }

            (Term Key, Term Default)? ReadLookup(Expr.Call call, Erlang.Pattern.Variable record) =>
                call.Arguments is [Expr.Literal k, Expr.Variable field, Expr.Literal initial] && record.Name == field.Name
                && TryResolveOrdinaryCallTarget(call, out _) ? (k.Value, initial.Value) : null;

            Action<bool>? Plan(
                Expr.Call call,
                string? saved,
                string? currentName,
                string? projected,
                Expr.Call? nestedCall = null
            )
            {
                if (call.Arguments.Count >= FirstReservedXRegister || call.Arguments.FirstOrDefault() is not Expr.Variable receiver
                    || receiver.Name != input.Name)
                    return null;

                var constants = new List<(int, Term)>();
                var stack = new List<(int, int)>();
                var live = new List<(int, int)>();
                int projection = -1;
                for (int i = 0; i < call.Arguments.Count; i++)
                {
                    var operand = call.Arguments[i];
                    if (operand is Expr.Variable variable)
                    {
                        if (outer.TryGetValue(variable.Name, out int slot))
                            stack.Add((i, slot));
                        else if (variable.Name == saved)
                            stack.Add((i, 1));
                        else if (variable.Name == currentName)
                            live.Add((i, 0));
                        else if (variable.Name == projected && projection < 0)
                            projection = i;
                        else
                            return null;
                    }
                    else if (ReferenceEquals(operand, nestedCall))
                        live.Add((i, 0));
                    else if (TryFoldSourceConstant(operand, out var literal))
                        constants.Add((i, literal));
                    else
                        return null;
                }

                if (live.Count > 1)
                    return null;

                return trim =>
                {
                    if (projection >= 0)
                        owner.EmitTuplePart(0, 2, projection);

                    owner.EmitOrderedTailMoves(
                        live,
                        constants,
                        stack,
                        trim ? null : [outer[third.Name], outer[first.Name]],
                        deferX0StackLoad: trim
                    );
                    if (trim)
                    {
                        EmitRangeTrim(slots - 1, 1);
                        ReloadOutgoingY(0, 0);
                    }
                };
            }

            void Complete(Action<bool> moves, Expr.Call effect, BeamSourceLocation previous)
            {
                moves(true);
                EmitBranchCall(effect, previous);
                Reply(1);
            }

            void Reply(int retained)
            {
                EmitOwnedRecordHeap(3, 0);
                owner.EmitTuplePart(
                    retained - 1,
                    data.Index,
                    0,
                    YRegisterTag
                );
                owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(result.Name)), (XRegisterTag, 0));
                owner.EmitFrameReturn(retained);
            }
        }
    }
}
