using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Retry edges carry the tail and all invariant arguments. The head
        // dies at its last use even though a later test may still retry.
        private bool TryEmitMaybeListLoop(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || function.Clauses is not [{ Guard: null } empty,
                {
                    Guard: null,
                    Body: Expr.Maybe
                    {
                        Clauses: [{ Guard: null, Patterns: [Erlang.Pattern.Variable ignored], Body: Expr.Call retry }]
                    } chain
                } step]
                || chain.Items.Count < 2 || !IsWildcard(ignored)
                || !HasOrdinaryClosedTryTarget(retry) || retry.Function != function.Name
                || retry.Arguments.Count != function.Arity || !AttributeLiteral.TryNormalizeConstant(empty.Body, out var result))
            {
                return false;
            }

            int column = -1;
            var fixedInputs = new Dictionary<string, int>(StringComparer.Ordinal);
            string? head = null;
            string? tail = null;
            for (int i = 0; i < function.Arity; i++)
            {
                if (retry.Arguments[i] is not Expr.Variable next)
                {
                    return false;
                }

                if (column < 0 && empty.Patterns[i] is Erlang.Pattern.List { Items.Count: 0, Tail: null }
                    && step.Patterns[i] is Erlang.Pattern.List { Items: [Erlang.Pattern.Variable h], Tail: Erlang.Pattern.Variable t }
                    && !IsWildcard(h) && !IsWildcard(t) && h.Name != t.Name && next.Name == t.Name)
                {
                    column = i;
                    head = h.Name;
                    tail = t.Name;
                }
                else if (step.Patterns[i] is not Erlang.Pattern.Variable input || IsWildcard(input)
                    || next.Name != input.Name || !fixedInputs.TryAdd(input.Name, i))
                {
                    return false;
                }
            }

            if (head is null || tail is null || fixedInputs.ContainsKey(head) || fixedInputs.ContainsKey(tail)
                || !HasUnconditionalParameters(empty with { Patterns = empty.Patterns.Where((_, i) => i != column).ToArray() }))
            {
                return false;
            }

            var slots = new Dictionary<string, int>(StringComparer.Ordinal) { [tail] = 0, [head] = 1 };
            foreach (var input in fixedInputs.OrderByDescending(input => input.Value))
            {
                slots.Add(input.Key, slots.Count);
            }

            var tests = new List<(Expr.Call Call, Atom Expected, string[] Inputs)>();
            int lastHeadUse = -1;
            foreach (var operation in chain.Items)
            {
                if (operation is not Expr.MaybeMatch { Pattern: Erlang.Pattern.Literal { Value: Atom atom }, Value: Expr.Call call }
                    || !TryResolveOrdinaryCallTarget(call, out _) || call.Arguments.Count == 0
                    || call.Arguments.Any(arg => arg is not Expr.Variable v || !slots.ContainsKey(v.Name)))
                {
                    return false;
                }

                var inputs = call.Arguments.Cast<Expr.Variable>().Select(variable => variable.Name).ToArray();
                if (inputs.Contains(head))
                {
                    lastHeadUse = tests.Count;
                }

                tests.Add((call, atom, inputs));
            }

            if (lastHeadUse < 1)
            {
                return false;
            }

            int nil = Label();
            int again = Label();
            owner.Op(IsNonemptyList, LabelTag, nil);
            owner.Operand(XRegisterTag, column);
            EmitFrameAllocation(function.Arity, slots.Count);
            foreach (var input in fixedInputs.OrderByDescending(input => input.Value))
            {
                SaveOutgoingX(input.Value, slots[input.Key]);
            }

            owner.EmitListParts(
                column,
                YRegisterTag,
                slots[head],
                YRegisterTag,
                slots[tail]
            );
            var at = location;
            for (int i = 0; i < tests.Count; i++)
            {
                var (call, expected, inputs) = tests[i];
                foreach (int target in Enumerable.Range(1, inputs.Length - 1).OrderBy(x => slots[inputs[x]]))
                {
                    ReloadOutgoingY(slots[inputs[target]], target);
                }

                // An incoming X register is still valid before the first
                // call if no preceding argument move overwrote it.
                if (i == lastHeadUse && inputs[0] != head)
                {
                    owner.EmitSlotKills([slots[head]]);
                }

                if (i == 0 && fixedInputs.TryGetValue(inputs[0], out int source) && source >= inputs.Length)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        source,
                        XRegisterTag,
                        0
                    );
                }
                else
                {
                    ReloadOutgoingY(slots[inputs[0]], 0);
                }

                if (i == lastHeadUse && inputs[0] == head)
                {
                    owner.EmitSlotKills([slots[head]]);
                }

                at = EmitBranchCall(call, at);
                int type = ReadResultType(call, []) == AtomTypeBits ? AtomTypeBits : ReadCallResultUnion(call);
                owner.EmitAtomTest(
                    0,
                    expected.Name,
                    again,
                    type
                );
            }

            owner.EmitFrameReturn(slots.Count);
            Mark(again);
            ReloadOutgoingY(slots[tail], column);
            foreach (var input in fixedInputs.OrderByDescending(input => input.Value))
            {
                ReloadOutgoingY(slots[input.Key], input.Value);
            }

            EmitTerminalCallTail(
                retry,
                null,
                true,
                slots.Count
            );
            Mark(nil);
            owner.Op(IsNil, LabelTag, failure);
            owner.Operand(XRegisterTag, column);
            owner.EmitLiteralReturn(result);

            return true;
        }

        // A failed literal match can jump straight to a constant return
        // only when every normal failure is that same tagged value.
        private TupleTerm? SingleMaybeFailure(Expr.Call call, Atom expected, Atom failureTag)
        {
            TupleTerm? failure = null;
            bool hasSuccess = false;
            if (!VisitLiteralResults(call, Accept, includeMaybe: true) || !hasSuccess)
            {
                return null;
            }

            return failure;

            bool Accept(Term literal)
            {
                if (literal.Equals(expected))
                {
                    hasSuccess = true;

                    return true;
                }

                if (literal is not TupleTerm { Items: [Atom tag, _] } pair || !tag.Equals(failureTag))
                {
                    return false;
                }

                failure ??= pair;

                return failure.Equals(pair);
            }
        }

        private bool TryEmitCheckedMaybeArguments(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity >= FirstReservedXRegister
                || function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [var parameter, ..],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Value: Expr.Variable nested } match,
                            Expr.Maybe
                        {
                            Items: [
                                    Expr.MaybeMatch
                            {
                                Pattern: Erlang.Pattern.Literal { Value: Atom firstKey },
                                Value: Expr.Call { Arguments: [Expr.Variable test] } first
                            },
                                    Expr.MaybeMatch
                            {
                                Pattern: Erlang.Pattern.Literal { Value: Atom secondKey },
                                Value: Expr.Call
                                {
                                    Arguments: [
                                                Expr.Call { Arguments: [Expr.Literal key, Expr.Variable input] } prepare,
                                                Expr.RecordAccess { Value: Expr.Variable objectName } access, ..]
                                } second
                            },
                                    Expr.Call tail],
                            Clauses: [
                                {
                                    Guard: null,
                                    Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable reason] }],
                                    Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom returned }, Expr.Variable detail] }
                                }]
                        }]
                    }
                } row]
                || !tag.Equals(returned) || IsWildcard(reason) || reason.Name != detail.Name || input.Name != nested.Name
                || ReadEventRecord(parameter) is not { Alias: null } outer
                || !outer.Fields.TryGetValue(nested.Name, out int nestedField)
                || !outer.Fields.TryGetValue(objectName.Name, out int checkedField)
                || ReadEventRecord(match.Pattern) is not { Alias: null } inner
                || !inner.Fields.TryGetValue(test.Name, out int predicateField)
                || !TryResolveOrdinaryCallTarget(prepare, out _) || !TryResolveOrdinaryCallTarget(tail, out var target)
                || SingleMaybeFailure(first, firstKey, tag) is not { } firstError
                || SingleMaybeFailure(second, secondKey, tag) is not { } secondError)
            {
                return false;
            }

            // Keep the matched tuples intact until each deferred read.
            // Distinguish binders from equality patterns and pinned reasons.
            var names = outer.Fields.Keys.ToHashSet(StringComparer.Ordinal);
            int width = function.Arity;
            var slots = new Dictionary<string, int>(StringComparer.Ordinal) { [nested.Name] = 0 };
            for (int i = 1; i < width; i++)
            {
                if (row.Patterns[i] is not Erlang.Pattern.Variable variable || IsWildcard(variable) || !names.Add(variable.Name))
                {
                    return false;
                }

                slots.Add(variable.Name, width - i);
            }

            if (!inner.Fields.Keys.All(names.Add) || names.Contains(reason.Name))
            {
                return false;
            }

            var reads = new List<(int Slot, int Field, int Destination)>();
            var moves = new List<(int Slot, int Destination)>();
            for (int i = 2; i < second.Arguments.Count; i++)
            {
                if (second.Arguments[i] is not Expr.Variable variable)
                {
                    return false;
                }

                if (slots.TryGetValue(variable.Name, out int slot))
                {
                    moves.Add((slot, i));
                }
                else if (inner.Fields.TryGetValue(variable.Name, out int projected))
                {
                    reads.Add((0, projected, i));
                }
                else if (outer.Fields.TryGetValue(variable.Name, out int field))
                {
                    reads.Add((width, field, i));
                }
                else
                {
                    return false;
                }
            }

            var outgoing = new List<(int Slot, int Destination)>();
            for (int i = 0; i < tail.Arguments.Count; i++)
            {
                if (tail.Arguments[i] is not Expr.Variable variable || !slots.TryGetValue(variable.Name, out int slot))
                {
                    return false;
                }

                outgoing.Add((slot, i));
            }

            var live = outgoing.Select(move => move.Slot).ToHashSet();
            var kills = Enumerable.Range(0, width + 1).Where(slot => !live.Contains(slot)).ToArray();
            int badMatch = Label();
            int badRecord = Label();
            int failedFirst = Label();
            int failedSecond = Label();
            EmitDetailRecordTest(
                0,
                outer.Count,
                outer.Tag,
                failure
            );
            owner.EmitTuplePart(0, nestedField, width);
            EmitDetailRecordTest(
                width,
                inner.Count,
                inner.Tag,
                badMatch
            );
            EmitFrameAllocation(width + 1, width + 1);
            for (int x = width; x >= 0; x--)
            {
                SaveOutgoingX(x, width - x);
            }

            owner.EmitTuplePart(width, predicateField, 0);
            var at = EmitBranchCall(first, location);
            owner.EmitAtomTest(
                0,
                firstKey.Name,
                failedFirst,
                AtomTypeBits | TupleTypeBits
            );
            ReloadOutgoingY(0, 1);
            owner.EmitConstant(key.Value, 0);
            at = EmitBranchCall(prepare, at);

            // A checked record access may throw. It must follow the
            // argument call even when its input was already available.
            owner.EmitTuplePart(
                width,
                checkedField,
                1,
                YRegisterTag
            );
            EmitDetailRecordTest(
                1,
                access.Arity,
                Term.A(access.Name),
                badRecord
            );
            owner.EmitTuplePart(1, access.Index, 1);
            foreach (var read in reads.OrderBy(read => read.Slot))
            {
                owner.EmitTuplePart(
                    read.Slot,
                    read.Field,
                    read.Destination,
                    YRegisterTag
                );
            }

            foreach (var move in moves.OrderBy(move => move.Slot))
            {
                ReloadOutgoingY(move.Slot, move.Destination);
            }

            owner.EmitSlotKills(kills);
            at = EmitBranchCall(second, at);
            owner.EmitAtomTest(
                0,
                secondKey.Name,
                failedSecond,
                AtomTypeBits | TupleTypeBits
            );
            foreach (var move in outgoing.OrderByDescending(move => move.Destination))
            {
                ReloadOutgoingY(move.Slot, move.Destination);
            }

            EmitPreparedFrameTail(new EntryCall(
                tail,
                target,
                [],
                []
            ), at, width + 1);
            Mark(failedSecond);
            owner.EmitConstant(secondError, 0);
            owner.EmitFrameReturn(width + 1);
            Mark(failedFirst);
            owner.EmitConstant(firstError, 0);
            owner.EmitFrameReturn(width + 1);
            EmitResultFailure(
                badRecord,
                new(access.PreprocessorFile ?? location.File, access.SourceLine),
                BadRecord,
                1
            );
            EmitResultFailure(
                badMatch,
                new(match.PreprocessorFile ?? location.File, match.SourceLine),
                BadMatch,
                width
            );

            return true;
        }

        private void EmitMaybe(Expr.Maybe conditional)
        {
            var incoming = new Dictionary<string, int>(variables, StringComparer.Ordinal);
            bool hasMatch = conditional.Items.Any(item => item is Expr.MaybeMatch);
            int failure = hasMatch ? Label() : 0;
            int failedValue = hasMatch ? Slot() : 0;
            for (int index = 0; index < conditional.Items.Count; index++)
            {
                if (conditional.Items[index] is Expr.MaybeMatch match)
                {
                    Expression(match.Value);
                    int value = Save();
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        YRegisterTag,
                        failedValue
                    );
                    Pattern(match.Pattern, value, failure);
                    if (index == conditional.Items.Count - 1)
                    {
                        Load(value);
                    }
                }
                else
                {
                    Expression(conditional.Items[index]);
                }
            }

            variables = incoming;
            if (!hasMatch)
            {
                return;
            }

            int done = Label();
            JumpTo(done);
            Mark(failure);
            if (conditional.Clauses.Count == 0)
            {
                Load(failedValue);
            }
            else
            {
                EmitCaseClauses(conditional.Clauses, failedValue, failureReason: ErlangErrorReasons.ElseClause);
            }

            Mark(done);
        }
    }
}
