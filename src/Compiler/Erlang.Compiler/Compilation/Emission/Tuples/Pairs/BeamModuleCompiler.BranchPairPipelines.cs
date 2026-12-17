using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Elements in X registers remain live through their last occurrence.
        // Allocate the spine from right to left, coalescing the final cell
        // with the outgoing argument even if it consumes that register.
        private void EmitJoinedSpine(IReadOnlyList<(int Tag, int Source)> items, int destination)
        {
            var uses = new int[items.Count + 1];
            foreach (var item in items)
            {
                if (item.Tag == XRegisterTag)
                {
                    uses[item.Source]++;
                }
            }

            int? tail = null;
            for (int index = items.Count - 1; index >= 0; index--)
            {
                var item = items[index];
                if (item.Tag == XRegisterTag)
                {
                    uses[item.Source]--;
                }

                int result = index == 0 ? destination : Array.IndexOf(uses, 0);
                EmitBranchCons(() => owner.Operand(item.Tag, item.Source), tail, result);
                tail = result;
            }
        }

        private bool TryEmitJoinedPairs(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable source, Erlang.Pattern.Variable parameter, Erlang.Pattern.Variable context],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right] },
                            Value: Expr.Call split
                        } first,
                        Expr.Match { Pattern: Erlang.Pattern.Variable key, Value: Expr.Call derive },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable low, Erlang.Pattern.Variable high] },
                            Value: Expr.Call project
                        } second,
                        Expr.Match { Pattern: Erlang.Pattern.Variable value, Value: Expr.Call fetch },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable text, Value: Expr.If
                            {
                                Clauses: [
                                {
                                    Guard: Expr.Binary { Operator: ErlangOperators.ExactEqual, Left: Expr.Variable condition, Right: var empty },
                                    Body: Expr.Binary
                                    {
                                        Operator: ErlangOperators.Append, Left: var prefix, Right:
                                  Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.Variable middle, Right: var suffix } inner
                                    } outer
                                },
                                { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: Expr.Variable other }]
                            }
                        },
                        Expr.Match { Pattern: Erlang.Pattern.Variable flag, Value: Expr.Case { Value: Expr.Call test } choice },
                        Expr.Call { Arguments: [Expr.Call { Arguments: [var title, Expr.List { Tail: null, Items: var sequence }] } build] } finish]
                    }
                }]
                || !DistinctBindings(
                    source,
                    parameter,
                    context,
                    left,
                    right,
                    key,
                    low,
                    high,
                    value,
                    text,
                    flag
                )
                || !MatchesVariables(split.Arguments, source) || !MatchesVariables(derive.Arguments, left, parameter)
                || !MatchesVariables(project.Arguments, key) || !MatchesVariables(fetch.Arguments, key, context)
                || !MatchesVariables(test.Arguments, key, context) || !IsNilExpression(empty)
                || condition.Name != right.Name || other.Name != right.Name || middle.Name != left.Name
                || !ReadBooleanBranches(choice, out var yes, out var no)
                || !TryFoldSourceConstant(yes, out var positive) || !TryFoldSourceConstant(no, out var negative)
                || !TryFoldSourceConstant(prefix, out var before) || !TryFoldSourceConstant(suffix, out var after)
                || !TryFoldSourceConstant(title, out var label)
                || !TryResolveOrdinaryCallTarget(split, out _) || !TryResolveOrdinaryCallTarget(derive, out _)
                || !TryResolveOrdinaryCallTarget(project, out _) || !TryResolveOrdinaryCallTarget(fetch, out _)
                || !TryResolveOrdinaryCallTarget(test, out _) || !TryResolveOrdinaryCallTarget(build, out _)
                || !TryResolveOrdinaryCallTarget(finish, out var module))
            {
                return false;
            }

            var sources = new Dictionary<string, (int Tag, int Source)>(StringComparer.Ordinal)
            {
                [low.Name] = (XRegisterTag, 1),
                [high.Name] = (XRegisterTag, 2),
                [flag.Name] = (XRegisterTag, 0),
                [value.Name] = (YRegisterTag, 0),
                [text.Name] = (YRegisterTag, 3)
            };
            var items = new List<(int Tag, int Source)>();
            foreach (var element in sequence)
            {
                if (element is not Expr.Variable variable || !sources.TryGetValue(variable.Name, out var operand))
                {
                    return false;
                }
                items.Add(operand);
            }
            if (items.Distinct().Count() != sources.Count)
            {
                return false;
            }

            int keep = Label();
            int join = Label();
            int accept = Label();
            int reject = Label();
            int done = Label();
            int invalid = Label();
            int badSecond = Label();
            int badFirst = Label();
            EmitFrameAllocation(3, 6);
            EmitFrameInitialization(0, 4);
            SaveOutgoingX(2, 4);
            SaveOutgoingX(1, 5);
            var at = EmitBranchCall(split, location);
            owner.EmitTupleCheck(0, 2, badFirst);
            EmitSavedTupleField(
                XRegisterTag,
                0,
                0,
                3
            );
            EmitSavedTupleField(
                XRegisterTag,
                0,
                1,
                2
            );
            ReloadOutgoingY(5, 1);
            EmitFrameInitialization(5, 6);
            ReloadOutgoingY(3, 0);
            at = EmitBranchCall(derive, at);
            SaveOutgoingX(0, 5);
            at = EmitBranchCall(project, at);
            SaveOutgoingX(0, 1);
            owner.EmitTupleCheck(0, 2, badSecond);
            ReloadOutgoingY(4, 1);
            ReloadOutgoingY(5, 0);
            at = EmitBranchCall(fetch, at);
            SaveOutgoingX(0, 0);
            owner.EmitNilTest(YRegisterTag, 2, keep);
            owner.EmitConstant(after, 1);
            ReloadOutgoingY(3, 0);
            EmitFrameInitialization(2, 4);
            owner.EmitArithmeticLine(inner.SourceLine, ref at);
            EmitAppend();
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(before, 0);
            owner.EmitArithmeticLine(outer.SourceLine, ref at);
            EmitAppend();
            SaveOutgoingX(0, 3);
            JumpTo(join);
            Mark(keep);
            owner.MoveRegister(
                YRegisterTag,
                2,
                YRegisterTag,
                3
            );

            Mark(join);
            ReloadOutgoingY(4, 1);
            ReloadOutgoingY(5, 0);
            EmitFrameInitialization(4, 6);
            at = EmitBranchCall(test, at);
            EmitBooleanSelector(accept, reject, invalid);
            owner.EmitConstant(positive, 0);
            JumpTo(done);
            Mark(reject);
            owner.EmitConstant(negative, 0);

            Mark(done);
            EmitOwnedRecordHeap(items.Count * ConsHeapWords, 1);
            owner.EmitTuplePart(
                1,
                0,
                1,
                YRegisterTag
            );
            owner.EmitTuplePart(
                1,
                1,
                2,
                YRegisterTag
            );
            EmitJoinedSpine(items, 1);
            EmitRangeTrim(6, 0);
            owner.EmitConstant(label, 0);
            at = EmitBranchCall(build, at);
            if (module is not null)
            {
                owner.EmitCallLine(finish, at);
            }
            EmitTerminalCallTail(
                finish,
                module,
                true,
                0
            );

            EmitBooleanCaseFailure(invalid, CaseSourceLocation(choice));
            EmitBinaryDetailBadMatch(badSecond, second, project);
            EmitBinaryDetailBadMatch(badFirst, first, split);

            return true;
        }

        private sealed record DeferredPair(Term? Constant, Term? Key, string? Input);
        private sealed record PairVector(List<DeferredPair> Reversed, Term? Suffix, string? Tail)
        {
            public int Words => Reversed.Sum(cell => ConsHeapWords + (cell.Constant is null ? 3 : 0));
        }

        private static PairVector? ReadPairVector(Expr expression, Dictionary<string, int> slots, string current)
        {
            if (expression is Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.List { Tail: null } prefix, Right: Expr.Variable tail })
                expression = prefix with { Tail = tail };

            if (expression is not Expr.List { Items.Count: > 0 } list)
                return null;

            string? end = null;
            Term? suffix = Nil.Value;
            if (list.Tail is Expr.Variable variable && slots.ContainsKey(variable.Name))
            {
                end = variable.Name;
                suffix = null;
            }
            else if (list.Tail is not null && !TryFoldSourceConstant(list.Tail, out suffix))
                return null;

            var cells = new List<DeferredPair>();
            int uses = 0;
            foreach (var item in list.Items.Reverse())
            {
                if (TryFoldSourceConstant(item, out var literal))
                {
                    if (cells.Count == 0 && suffix is not null)
                        suffix = new Cons(literal, suffix);
                    else
                        cells.Add(new(literal, null, null));
                }
                else if (item is Expr.Tuple { Items: [var key, Expr.Variable value] }
                    && TryFoldSourceConstant(key, out var marker) && (value.Name == current || slots.ContainsKey(value.Name)))
                {
                    if (value.Name == current)
                        uses++;

                    cells.Add(new(null, marker, value.Name));
                }
                else
                    return null;
            }

            return uses == 1 ? new(cells, suffix, end) : null;
        }

        // Keep the final call result in X0 until its last use. Pure cells can be built
        // backwards, so only the completed suffix and one pair need registers.
        private void EmitPairVector(PairVector vector, Dictionary<string, int> slots, string current)
        {
            bool live = true;
            int? suffix = null;
            foreach (var cell in vector.Reversed)
            {
                int head = 0;
                if (cell.Key is { } key)
                {
                    bool consumes = cell.Input == current;
                    if (consumes)
                        live = false;

                    head = consumes ? 0 : suffix is int previous ? previous + 1 : live ? 1 : 0;
                    owner.EmitTupleHeader(XRegisterTag, 2, head);
                    owner.LiteralOperand(key);
                    if (consumes)
                        owner.Operand(XRegisterTag, 0);
                    else
                        owner.Operand(YRegisterTag, slots[cell.Input!]);
                }

                owner.instructions.WriteByte(PutList);
                if (cell.Constant is { } value)
                    owner.LiteralOperand(value);
                else
                    owner.Operand(XRegisterTag, head);

                if (suffix is int register)
                    owner.Operand(XRegisterTag, register);
                else if (vector.Tail is { } end)
                    owner.Operand(YRegisterTag, slots[end]);
                else
                    owner.LiteralOperand(vector.Suffix!);

                suffix = live ? 1 : 0;
                owner.Operand(XRegisterTag, suffix.Value);
            }
        }

        private sealed record PairVectorStep(
            Expr.Call Call,
            int Ordinal,
            Term? Prepend,
            List<(int Destination, Term Value)> Literals,
            List<(int Destination, int Source)> Sources
        );

        private sealed record PairVectorPlan(
            List<PairVectorStep> Steps,
            Dictionary<string, int> Ordinals,
            int Width,
            List<(PairVector Vector, string Current)> Results
        );

        private PairVectorPlan? ReadPairVectorPlan(
            Expr body,
            Erlang.Pattern.Variable source,
            Dictionary<string, int> shared,
            Dictionary<string, Term> constants,
            HashSet<string> parameters
        )
        {
            if (body is not Expr.Sequence sequence)
                return null;

            var slots = new Dictionary<string, int>(shared, StringComparer.Ordinal);
            var names = new HashSet<string>(parameters, StringComparer.Ordinal);
            var stages = new List<PairVectorStep>();
            var results = new List<(PairVector, string)>();
            int next = shared.Count;
            string? current = null;
            string? previous = null;
            var items = sequence.Items.SkipLast(1).Where(item => item is not Expr.Literal).ToArray();
            for (int i = 0; i < items.Length; i++)
            {
                if (items[i] is not Expr.Match { Pattern: Erlang.Pattern.Variable output } match || !BindOnce(names, output))
                    return null;

                var value = SubstituteConstants(match.Value, constants);
                if (value is Expr.List { Tail: not Expr.Call } || value is Expr.Binary { Operator: ErlangOperators.Append })
                {
                    if (current is null || ReadPairVector(value, slots, current) is not { } vector)
                        return null;

                    results.Add((vector, current));
                    current = output.Name;

                    continue;
                }

                if (current is not null)
                    return null;

                bool last = i + 1 == items.Length || items[i + 1] is Expr.Match
                {
                    Value: Expr.List { Tail: not Expr.Call }
                    or Expr.Binary { Operator: ErlangOperators.Append }
                };
                bool penultimate = !last && (i + 2 == items.Length || items[i + 2] is Expr.Match
                {
                    Value: Expr.List { Tail: not Expr.Call } or Expr.Binary { Operator: ErlangOperators.Append }
                });
                Term? marker = null;
                int reused = -1;
                if (value is Expr.List { Items: [Expr.Tuple { Items: [var key, Expr.Variable operand] }], Tail: Expr.Call tail })
                {
                    if (last || penultimate || previous != operand.Name || !slots.Remove(operand.Name, out reused)
                        || !TryFoldSourceConstant(key, out marker))
                        return null;

                    value = tail;
                }

                if (value is not Expr.Call call || !TryResolveOrdinaryCallTarget(call, out _)
                    || (last || stages.Count == 0) && !MatchesVariables(call.Arguments, source))
                    return null;

                var literals = new List<(int, Term)>();
                var sources = new List<(int, int)>();
                for (int k = 0; k < call.Arguments.Count; k++)
                {
                    if (call.Arguments[k] is Expr.Variable argument && slots.TryGetValue(argument.Name, out int position))
                        sources.Add((k, position));
                    else if (TryFoldSourceConstant(call.Arguments[k], out var literal))
                        literals.Add((k, literal));
                    else
                        return null;
                }

                int ordinal = last ? -1 : penultimate ? 0 : reused >= 0 ? reused : next++;
                stages.Add(new(
                    call,
                    ordinal,
                    marker,
                    literals,
                    sources
                ));
                if (last)
                {
                    slots.Remove(source.Name);
                    current = output.Name;
                }
                else
                    slots.Add(output.Name, ordinal);

                previous = output.Name;
            }

            if (current is null || ReadPairVector(SubstituteConstants(sequence.Items[^1], constants), slots, current) is not { } final)
                return null;

            results.Add((final, current));

            return new(
                stages,
                slots,
                next,
                results
            );
        }

        private bool TryEmitBranchPairPipelines(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.IsInlineFailure
                || owner.receiveScratchRegisters is not null || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [{ Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: var expression }]
                || IsWildcard(input))
                return false;

            IReadOnlyList<Expr> items = expression is Expr.Sequence block ? block.Items : [expression];
            if (items.Count == 0 || items[^1] is not Expr.Case { Clauses.Count: >= 2 } choice)
                return false;

            var assigned = new HashSet<string>(StringComparer.Ordinal) { input.Name };
            var constants = new Dictionary<string, Term>(StringComparer.Ordinal);
            var shared = new Dictionary<string, int>(StringComparer.Ordinal) { [input.Name] = 0 };
            var calls = new List<Expr.Call>();
            string? last = null;
            foreach (var item in items.SkipLast(1))
            {
                if (item is Expr.Literal)
                    continue;

                if (item is not Expr.Match { Pattern: Erlang.Pattern.Variable variable } match || !BindOnce(assigned, variable))
                    return false;

                if (TryFoldSourceConstant(match.Value, out var constant))
                {
                    constants.Add(variable.Name, constant);

                    continue;
                }

                if (match.Value is not Expr.Call call || !MatchesVariables(call.Arguments, input) || !TryResolveOrdinaryCallTarget(call, out _))
                    return false;

                calls.Add(call);
                last = variable.Name;
                shared.Add(last, shared.Count);
            }

            if (choice.Value is Expr.Call predicate && MatchesVariables(predicate.Arguments, input)
                && TryResolveOrdinaryCallTarget(predicate, out _) && choice.Clauses is [
                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom skip }], Body: var stop },
                { Guard: null, Patterns: [Erlang.Pattern.Variable parameter], Body: var continuation }]
                && BindOnce(assigned, parameter) && TryFoldSourceConstant(stop, out var empty))
            {
                shared.Add(parameter.Name, shared.Count);
                if (ReadPairVectorPlan(
                    continuation,
                    input,
                    shared,
                    constants,
                    assigned
                ) is not { } plan
                    || plan.Width >= FirstReservedXRegister)
                    return false;

                calls.Add(predicate);
                int frame = plan.Width;
                int more = Label();
                var at = EmitPrefix(frame);
                SaveOutgoingX(0, frame - shared.Count);
                owner.Op(ExactEqualTest, LabelTag, more);
                if (ReadResultType(predicate, []) == AtomTypeBits)
                    owner.EmitTypedRegister(0, AtomTypeBits);
                else
                    owner.Operand(XRegisterTag, 0);

                owner.LiteralOperand(skip);
                owner.EmitConstant(empty, 0);
                owner.EmitFrameReturn(frame);
                Mark(more);
                EmitPairVectorPlan(plan, frame, at);

                return true;
            }

            if (choice.Value is not Expr.Variable selector || last is null || selector.Name != last || !shared.Remove(last))
                return false;

            var variants = new Dictionary<Atom, PairVectorPlan>();
            foreach (var branch in choice.Clauses)
            {
                if (branch is not { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }] })
                    return false;

                constants[last] = key;
                if (ReadPairVectorPlan(
                    branch.Body,
                    input,
                    shared,
                    constants,
                    assigned
                ) is not { } variant
                    || variant.Width >= FirstReservedXRegister || !variants.TryAdd(key, variant))
                    return false;
            }

            int width = variants.Values.Max(plan => plan.Width);
            var previous = EmitPrefix(width);
            var arms = variants.OrderByDescending(v => v.Key, Comparer<Atom>.Create(CompareAtoms))
                .Select(v => (v.Key, v.Value, Target: Label())).ToArray();
            int failed = Label();
            EmitAtomMatrixSelection(0, failed, arms.Reverse().Select(arm => (arm.Key, arm.Target)));
            foreach (var arm in arms)
            {
                Mark(arm.Target);
                EmitPairVectorPlan(arm.Value, width, previous);
            }

            EmitBooleanCaseFailure(failed, CaseSourceLocation(choice));

            return true;

            BeamSourceLocation EmitPrefix(int count)
            {
                EmitFrameAllocation(1, count);
                if (count > 1)
                    EmitFrameInitialization(0, count - 1);

                SaveOutgoingX(0, count - 1);
                var at = location;
                for (int i = 0; i < calls.Count; i++)
                {
                    if (i > 0)
                    {
                        SaveOutgoingX(0, count - 1 - i);
                        ReloadOutgoingY(count - 1, 0);
                    }

                    at = EmitBranchCall(calls[i], at);
                }

                return at;
            }
        }

        private void EmitPairVectorPlan(PairVectorPlan plan, int frame, BeamSourceLocation at)
        {
            var slots = plan.Ordinals.ToDictionary(pair => pair.Key, pair => frame - 1 - pair.Value, StringComparer.Ordinal);
            int active = frame;
            for (int i = 0; i < plan.Steps.Count; i++)
            {
                var step = plan.Steps[i];
                if (i > 0 && plan.Steps[i - 1].Ordinal == 0)
                {
                    owner.Op(Swap, YRegisterTag, frame - 1);
                    owner.Operand(XRegisterTag, 0);
                }
                else
                {
                    owner.EmitOrderedTailMoves([], [], step.Sources.Select(p => (p.Destination, frame - 1 - p.Source)).ToList());
                    owner.EmitOrderedTailMoves([], step.Literals);
                }

                // A single terminal call kills the original context. Move the lowest
                // surviving slot there, allowing the entire dead prefix to be trimmed.
                if (plan.Steps.Count == 1 && plan.Width > 1 && plan.Width < frame)
                {
                    int lowest = frame - plan.Width;
                    owner.MoveRegister(
                        YRegisterTag,
                        lowest,
                        YRegisterTag,
                        frame - 1
                    );
                    int remove = lowest + 1;
                    active -= remove;
                    foreach (string key in slots.Keys.ToArray())
                        slots[key] = (slots[key] == lowest ? frame - 1 : slots[key]) - remove;

                    EmitRangeTrim(remove, active);
                }

                at = EmitBranchCall(step.Call, at);
                if (step.Prepend is { } keyTag)
                {
                    int slot = frame - 1 - step.Ordinal;
                    EmitOwnedRecordHeap(3 + ConsHeapWords, 1);
                    owner.EmitTupleHeader(XRegisterTag, 2, 1);
                    owner.LiteralOperand(keyTag);
                    owner.Operand(YRegisterTag, slot);
                    owner.Op(PutList, XRegisterTag, 1);
                    owner.Operand(XRegisterTag, 0);
                    owner.Operand(YRegisterTag, slot);
                }
                else if (step.Ordinal > 0)
                    SaveOutgoingX(0, frame - 1 - step.Ordinal);
            }

            EmitOwnedRecordHeap(plan.Results.Sum(result => result.Vector.Words), 1);
            foreach (var result in plan.Results)
                EmitPairVector(result.Vector, slots, result.Current);

            owner.EmitFrameReturn(active);
        }
    }
}
