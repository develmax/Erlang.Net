using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private Action? ReadLiteralMessage(List<Clause> rows, int failure)
        {
            if (rows is not [
                {
                    Guard: Expr.Call guard, Patterns: [var left, Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, var a, Pattern.Variable peer] }],
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Binary
                        {
                            Operator: ErlangOperators.Send, Left: Expr.Variable dest,
                            Right: Expr.Tuple { Items: [Expr.Literal { Value: Atom prefix }, Expr.Call bif] }
                        } send,
                        Expr.Call { Arguments: [Expr.Variable forwarded] } first]
                    }
                },
                {
                    Guard: null, Patterns: [var right, Pattern.Tuple { Items: [Pattern.Literal { Value: Atom other }, var b, var c] }],
                    Body: Expr.Call { Arguments: [Expr.Variable fallback] } second
                }]
                || MessageShape(left) is not (Pattern.Literal { Value: Atom value }, { } x)
                || MessageShape(right) is not (Pattern.Literal { Value: Atom repeated }, { } y)
                || !IsWildcard(a) || !IsWildcard(b) || !IsWildcard(c) || !DistinctBindings(x, peer) || !DistinctBindings(y)
                || !value.Equals(repeated) || !tag.Equals(other) || !MatchesDispatchGuard(guard, IsPid, peer.Name)
                || dest.Name != peer.Name || !IsImmediateBif(bif) || forwarded.Name != x.Name || fallback.Name != y.Name
                || !TryResolveOrdinaryCallTarget(first, out _) || !TryResolveOrdinaryCallTarget(second, out _))
            {
                return null;
            }

            return () =>
            {
                int skip = Label();
                owner.EmitAtomTest(0, value.Name, failure);
                owner.EmitRecordTest(
                    failure,
                    XRegisterTag,
                    1,
                    tag,
                    3
                );
                owner.EmitTuplePart(1, 2, 0);
                owner.Op(IsPid, LabelTag, skip);
                owner.Operand(XRegisterTag, 0);
                EmitFrameAllocation(1, 0, 3);
                EmitNullaryValue(bif, 1);
                EmitMessagePair(prefix, XRegisterTag, 1);
                EmitMessageSource(send, location);
                owner.EmitConstant(value, 0);
                EmitBranchTail(first, 0, new BeamSourceLocation(location.File, send.SourceLine));
                Mark(skip);
                owner.EmitConstant(value, 0);
                EmitPreparedTail(second, location);
            };
        }

        private Action? ReadRecordMessage(List<Clause> group, int failure, List<(int Label, Expr.Match Match)> errors)
        {
            if (group is not [var row] || MessageShape(row.Patterns[0]) is not (Pattern.Tuple { Items: [_, var item] }, var message)
                || MessageShape(row.Patterns[1]) is not (Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, var first, var second] }, var state))
            {
                return null;
            }

            Action? action = null;
            if (state is not null && message is null && row.Guard is null && item is Pattern.Variable payload
                && row.Body is Expr.Sequence { Items: [Expr.Binary { Operator: ErlangOperators.Send, Left: Expr.Variable recipient, Right: Expr.Tuple tuple } send, Expr.Variable result] }
                && result.Name == state.Name && tuple.Items is [Expr.Literal prefix, .., Expr.Variable forwarded] && forwarded.Name == payload.Name)
            {
                int index = IsWildcard(first) ? 2 : 1;
                var receiver = index == 1 ? first : second;
                if (!IsWildcard(index == 1 ? second : first) || receiver is not Pattern.Variable dest || dest.Name != recipient.Name
                    || !DistinctBindings(state, payload, dest) || !(tuple.Items.Count == 2 || tuple.Items.Count == 3 && IsImmediateBif(tuple.Items[1])))
                {
                    return null;
                }

                action = () =>
                {
                    EmitFrameAllocation(4, 1, tuple.Items.Count + 1);
                    SaveOutgoingX(1, 0);
                    if (tuple.Items.Count == 3)
                    {
                        EmitNullaryValue((Expr.Call)tuple.Items[1], 0);
                    }

                    owner.EmitTupleHeader(XRegisterTag, tuple.Items.Count, 1);
                    owner.LiteralOperand(prefix.Value);
                    if (tuple.Items.Count == 3)
                    {
                        owner.Operand(XRegisterTag, 0);
                    }

                    owner.Operand(XRegisterTag, 3);
                    owner.EmitTuplePart(
                        0,
                        index,
                        0,
                        YRegisterTag
                    );
                    EmitMessageSource(send, location);
                    ReloadOutgoingY(0, 0);
                    owner.EmitFrameReturn(1);
                };
            }
            else if (state is null && message is not null && row.Guard is null && IsWildcard(item) && IsWildcard(first)
                && second is Pattern.Tuple { Items: [Pattern.Literal { Value: Atom nested }, var ignored] } && IsWildcard(ignored)
                && row.Body is Expr.Call { Arguments: [Expr.Variable original] } call && original.Name == message.Name
                && TryResolveOrdinaryCallTarget(call, out _))
            {
                action = () =>
                {
                    owner.EmitTuplePart(1, 2, 2);
                    owner.EmitRecordTest(
                        failure,
                        XRegisterTag,
                        2,
                        nested,
                        2
                    );
                    EmitPreparedTail(call, location);
                };
            }
            else if (state is null && message is not null && item is Pattern.Variable peer && first is Pattern.Variable parent
                && second is Pattern.Variable repeated && repeated.Name == peer.Name && DistinctBindings(message, peer, parent)
                && row.Guard is Expr.Call guard && MatchesDispatchGuard(guard, IsPid, peer.Name)
                && row.Body is Expr.Sequence
                {
                    Items: [
                    Expr.Binary
                    {
                        Operator: ErlangOperators.Send, Left: Expr.Variable target,
                        Right: Expr.Tuple { Items: [Expr.Literal { Value: Atom signal }, Expr.Call bif] }
                    } notify,
                    Expr.Call { Arguments: [Expr.Variable saved] } finish]
                }
                && saved.Name == message.Name && target.Name == parent.Name && IsImmediateBif(bif)
                && TryResolveOrdinaryCallTarget(finish, out _))
            {
                action = () =>
                {
                    owner.EmitTuplePart(1, 2, 2);
                    owner.Op(ExactEqualTest, LabelTag, failure);
                    owner.Operand(XRegisterTag, 2);
                    owner.Operand(XRegisterTag, 3);
                    owner.Op(IsPid, LabelTag, failure);
                    owner.Operand(XRegisterTag, 3);
                    EmitFrameAllocation(2, 1, 3);
                    SaveOutgoingX(0, 0);
                    EmitNullaryValue(bif, 0);
                    EmitMessagePair(
                        signal,
                        XRegisterTag,
                        0,
                        0
                    );
                    owner.EmitTuplePart(1, 1, 1);
                    owner.Op(Swap, XRegisterTag, 0);
                    owner.Operand(XRegisterTag, 1);
                    EmitMessageSource(notify, location);
                    ReloadOutgoingY(0, 0);
                    EmitBranchTail(finish, 1, new BeamSourceLocation(location.File, notify.SourceLine));
                };
            }
            else if (state is null && message is null && row.Guard is null && item is Pattern.Variable sender
                && first is Pattern.Variable retained && DistinctBindings(sender, retained) && row.Body is Expr.Sequence sequence)
            {
                action = ReadCheckedMessageUpdate(
                    sender,
                    retained,
                    second,
                    sequence,
                    failure,
                    errors
                );
            }

            if (action is null)
            {
                return null;
            }

            return () =>
            {
                owner.EmitRecordTest(
                    failure,
                    XRegisterTag,
                    1,
                    tag,
                    3
                );
                action();
            };
        }

        private Action? ReadCheckedMessageUpdate(
            Pattern.Variable sender,
            Pattern.Variable retained,
            Pattern state,
            Expr.Sequence sequence,
            int failure,
            List<(int Label, Expr.Match Match)> errors
        )
        {
            if (sequence.Items is not [
                Expr.Call { Arguments: [Expr.Variable input] } watch, ..,
                Expr.Binary
                {
                    Operator: ErlangOperators.Send, Left: Expr.Variable target,
                    Right: Expr.Match
                    {
                        Pattern: Pattern.Tuple { Items: [Pattern.Literal { Value: Atom expected }, var ignored] },
                        Value: Expr.Call { Arguments: [Expr.Literal key] } take
                    } match
                } send, Expr.RecordConstruction record]
                || !IsWildcard(ignored) || input.Name != sender.Name || target.Name != retained.Name
                || !TryResolveOrdinaryCallTarget(watch, out _) || !TryResolveOrdinaryCallTarget(take, out _)
                || RecordExpressions.Create(record).Items is not [Expr.Literal tag, Expr.Variable saved, Expr.Variable value]
                || saved.Name != retained.Name || value.Name != sender.Name)
            {
                return null;
            }

            Action prepare;
            if (state is Pattern.Literal { Value: Atom initial } && sequence.Items.Count == 3)
            {
                prepare = () =>
                {
                    owner.EmitAtomTest(4, initial.Name, failure);
                    EmitFrameAllocation(4, 2);
                    SaveOutgoingX(2, 0);
                    SaveOutgoingX(3, 1);
                    owner.MoveRegister(
                        XRegisterTag,
                        3,
                        XRegisterTag,
                        0
                    );
                    EmitBranchCall(watch, location);
                };
            }
            else if (state is Pattern.Tuple { Items: [Pattern.Literal { Value: Atom nested }, Pattern.Variable reference] }
                && DistinctBindings(sender, retained, reference)
                && sequence.Items is [_, Expr.Call { Arguments: [Expr.Variable arg, var options] } clear,
                    Expr.Binary
                {
                    Operator: ErlangOperators.Send, Left: Expr.Variable dest,
                    Right: Expr.Tuple { Items: [Expr.Literal { Value: Atom prefix }, Expr.Call bif] }
                } notify, _, _]
                && arg.Name == reference.Name && dest.Name == sender.Name && IsImmediateBif(bif)
                && TryResolveOrdinaryCallTarget(clear, out _) && TryFoldSourceConstant(options, out var constant))
            {
                prepare = () =>
                {
                    owner.EmitRecordTest(
                        failure,
                        XRegisterTag,
                        4,
                        nested,
                        2
                    );
                    EmitFrameAllocation(5, 3);
                    SaveOutgoingX(2, 0);
                    SaveOutgoingX(4, 1);
                    SaveOutgoingX(3, 2);
                    owner.MoveRegister(
                        XRegisterTag,
                        3,
                        XRegisterTag,
                        0
                    );
                    var at = EmitBranchCall(watch, location);
                    owner.EmitTuplePart(
                        1,
                        1,
                        0,
                        YRegisterTag
                    );
                    owner.EmitConstant(constant, 1);
                    owner.MoveRegister(
                        YRegisterTag,
                        0,
                        YRegisterTag,
                        1
                    );
                    TrimConsumedInput(2);
                    at = EmitBranchCall(clear, at);
                    EmitOwnedRecordHeap(3, 0);
                    EmitNullaryValue(bif, 0);
                    EmitMessagePair(prefix, XRegisterTag, 0);
                    ReloadOutgoingY(1, 0);
                    EmitMessageSource(notify, at);
                };
            }
            else
            {
                return null;
            }

            return () =>
            {
                int bad = Label();
                errors.Add((bad, match));
                owner.EmitTuplePart(1, 1, 2);
                owner.EmitTuplePart(1, 2, 4);
                prepare();
                owner.EmitConstant(key.Value, 0);
                var at = EmitBranchCall(take, location);
                owner.EmitRecordTest(
                    bad,
                    XRegisterTag,
                    0,
                    expected,
                    2
                );
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(0, 0);
                EmitMessageSource(send, at);
                EmitOwnedRecordHeap(4, 0);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(tag.Value);
                owner.Operand(YRegisterTag, 0);
                owner.Operand(YRegisterTag, 1);
                owner.EmitFrameReturn(2);
            };
        }

        private static (Pattern Shape, Pattern.Variable? Alias) MessageShape(Pattern pattern) =>
            pattern is AliasPattern alias && TryReadPatternAlias(alias, out var name, out var shape)
                ? (shape, name) : (pattern, null);

        private bool TryEmitMessageMatrix(FunctionDefinition function, int failure)
        {
            if (function.Arity != 2 || function.Clauses.Count < 3)
            {
                return false;
            }

            var groups = new Dictionary<Atom, List<Clause>>();
            var literals = new List<Clause>();
            var errors = new List<(int Label, Expr.Match Match)>();
            Action? wide = null;
            foreach (var clause in function.Clauses)
            {
                var (shape, alias) = MessageShape(clause.Patterns[0]);
                if (shape is Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, _] })
                {
                    if (!groups.TryGetValue(tag, out var rows))
                    {
                        groups.Add(tag, rows = []);
                    }

                    rows.Add(clause);
                }
                else if (shape is Pattern.Literal { Value: Atom })
                {
                    literals.Add(clause);
                }
                else if (wide is null && alias is not null && shape is Pattern.Tuple tuple
                    && ReadWideMessage(
                        clause,
                        tuple,
                        alias,
                        failure
                    ) is { } plan)
                {
                    wide = plan;
                }
                else
                {
                    return false;
                }
            }

            if (wide is null || groups.Count < 2)
            {
                return false;
            }

            var constant = ReadLiteralMessage(literals, failure);
            if (literals.Count > 0 && constant is null)
            {
                return false;
            }

            var actions = new List<(Atom Key, Action Emit)>();
            foreach (var group in groups.OrderBy(pair => pair.Key, Comparer<Atom>.Create(CompareAtoms)))
            {
                var action = ReadListMessage(group.Value, failure) ?? ReadRecordMessage(group.Value, failure, errors);
                if (action is null)
                {
                    return false;
                }

                actions.Add((group.Key, action));
            }

            int other = constant is null ? failure : Label();
            int multi = Label();
            int pair = Label();
            owner.Op(IsTuple, LabelTag, other);
            owner.Operand(XRegisterTag, 0);
            EmitTwoArities(
                2,
                pair,
                5,
                multi,
                failure
            );
            Mark(multi);
            wide();
            Mark(pair);
            owner.EmitTuplePart(0, 0, 2);
            owner.EmitTuplePart(0, 1, 3);
            var arms = actions.Select(action => (action.Key, Target: Label(), action.Emit)).ToArray();
            EmitAtomMatrixSelection(2, failure, arms.Select(arm => (arm.Key, arm.Target)));
            foreach (var arm in arms.Reverse())
            {
                Mark(arm.Target);
                arm.Emit();
            }

            if (constant is not null)
            {
                Mark(other);
                constant();
            }

            foreach (var (label, match) in errors)
            {
                EmitResultFailure(
                    label,
                    new BeamSourceLocation(location.File, match.SourceLine),
                    BadMatch,
                    0
                );
            }

            return true;
        }

        private Action? ReadWideMessage(
            Clause clause,
            Pattern.Tuple tuple,
            Pattern.Variable alias,
            int failure
        )
        {
            if (clause.Guard is not null || alias.Name == VariableScopeNames.Wildcard
                || tuple.Items is not [Pattern.Literal { Value: Atom tag }, var a, Pattern.Literal { Value: Atom kind }, var b, var c]
                || !IsWildcard(a) || !IsWildcard(b) || !IsWildcard(c))
            {
                return null;
            }

            Action tail;
            if (IsWildcard(clause.Patterns[1]) && clause.Body is Expr.Call { Arguments: [Expr.Variable variable] } call
                && alias.Name == variable.Name && TryResolveOrdinaryCallTarget(call, out _))
            {
                tail = () => EmitPreparedTail(call, location);
            }
            else if (clause.Patterns[1] is Pattern.Variable state && DistinctBindings(alias, state)
                && clause.Body is Expr.Sequence
                {
                    Items: [
                    Expr.Binary
                    {
                        Operator: ErlangOperators.Send,
                        Left: Expr.Call { DynamicRemote: false, Function: AutoImportNames.Element, Arguments: [Expr.Literal { Value: Integer index }, Expr.Variable input] } element,
                        Right: Expr.Tuple { Items: [Expr.Literal prefix, Expr.Call bif, Expr.Variable value] }
                    } send,
                    Expr.Call { Arguments: [Expr.Variable saved] } finish]
                }
                && owner.ResolvesErlangBif(element) && input.Name == state.Name && value.Name == alias.Name
                && saved.Name == alias.Name && IsImmediateBif(bif) && TryResolveOrdinaryCallTarget(finish, out _))
            {
                tail = () =>
                {
                    owner.EmitCallLine(element, location);
                    owner.Op(BifTwo, LabelTag, 0);
                    owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, element.Function, 2));
                    owner.LiteralOperand(index);
                    owner.Operand(XRegisterTag, 1);
                    owner.Operand(XRegisterTag, 1);
                    EmitFrameAllocation(2, 1, 4);
                    SaveOutgoingX(0, 0);
                    EmitNullaryValue(bif, 0);
                    owner.EmitTupleHeader(XRegisterTag, 3);
                    owner.LiteralOperand(prefix.Value);
                    owner.Operand(XRegisterTag, 0);
                    owner.Operand(YRegisterTag, 0);
                    owner.Op(Swap, XRegisterTag, 0);
                    owner.Operand(XRegisterTag, 1);
                    EmitMessageSource(send, CallLocation(element, location));
                    ReloadOutgoingY(0, 0);
                    EmitBranchTail(finish, 1, new BeamSourceLocation(location.File, send.SourceLine));
                };
            }
            else
            {
                return null;
            }

            return () =>
            {
                owner.EmitTuplePart(0, 0, 2);
                owner.EmitAtomTest(2, tag.Name, failure);
                owner.EmitTuplePart(0, 2, 2);
                owner.EmitAtomTest(2, kind.Name, failure);
                tail();
            };
        }

        private Action? ReadListMessage(List<Clause> group, int failure)
        {
            if (group is [
                {
                    Guard: null, Patterns: [Pattern.Tuple { Items: [_, Pattern.Variable single] }, Pattern.Variable list],
                    Body: Expr.Binary
                    {
                        Operator: ErlangOperators.Append, Left: Expr.Variable left,
                        Right: Expr.List { Tail: null, Items: [Expr.Variable item] }
                    } append
                }]
                && DistinctBindings(single, list) && left.Name == list.Name && item.Name == single.Name)
            {
                return () =>
                {
                    EmitOwnedRecordHeap(2, 4);
                    owner.MoveRegister(
                        XRegisterTag,
                        1,
                        XRegisterTag,
                        0
                    );
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 3), null, 1);
                    var at = location;
                    owner.EmitArithmeticLine(append.SourceLine, ref at);
                    owner.Op(TailExternalCall, BeamWire.UnsignedTag, 2);
                    owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.Append, 2));
                };
            }

            if (group is not [
                {
                    Guard: null, Patterns: [Pattern.Tuple { Items: [_, Pattern.Variable a] }, AliasPattern alias],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Binary
                        {
                            Operator: ErlangOperators.Send, Left: Expr.Variable first,
                            Right: Expr.Tuple { Items: [Expr.Literal { Value: Atom no }, Expr.Call bif] }
                        } reject, Expr.Variable nil]
                    }
                },
                {
                    Guard: null, Patterns: [Pattern.Tuple { Items: [_, Pattern.Variable b] }, Pattern.List { Items: [Pattern.Variable head], Tail: Pattern.Variable tail }],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Binary
                        {
                            Operator: ErlangOperators.Send, Left: Expr.Variable second,
                            Right: Expr.Tuple { Items: [Expr.Literal { Value: Atom yes }, Expr.Variable payload] }
                        } accept, Expr.Variable rest]
                    }
                }]
                || !TryReadPatternAlias(alias, out var name, out var shape) || !IsEmptyListPattern(shape)
                || !DistinctBindings(a, name) || !DistinctBindings(b, head, tail)
                || first.Name != a.Name || nil.Name != name.Name || second.Name != b.Name || payload.Name != head.Name
                || rest.Name != tail.Name || !IsImmediateBif(bif))
            {
                return null;
            }

            return () =>
            {
                int empty = Label();
                owner.EmitNonemptyList(1, empty);
                EmitFrameAllocation(4, 1, 3);
                owner.Op(GetList, XRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(YRegisterTag, 0);
                Complete(accept, yes);
                Mark(empty);
                owner.Op(IsNil, LabelTag, failure);
                owner.Operand(XRegisterTag, 1);
                EmitFrameAllocation(4, 1, 3);
                SaveOutgoingX(1, 0);
                EmitNullaryValue(bif, 0);
                Complete(reject, no);
            };

            void Complete(Expr.Binary send, Atom tag)
            {
                EmitMessagePair(tag, XRegisterTag, 0);
                owner.MoveRegister(
                    XRegisterTag,
                    3,
                    XRegisterTag,
                    0
                );
                EmitMessageSource(send, location);
                ReloadOutgoingY(0, 0);
                owner.EmitFrameReturn(1);
            }
        }

        private bool TryEmitGroupedArityDispatch(FunctionDefinition function)
        {
            if (function.Arity == 2)
            {
                return TryEmitAtomArityDispatch(function);
            }

            if (function.Clauses is not [
                ..,
                {
                    Guard: null, Patterns: [
                    Pattern.Variable { Name: VariableScopeNames.Wildcard },
                    Pattern.Variable { Name: VariableScopeNames.Wildcard },
                    Pattern.Variable { Name: VariableScopeNames.Wildcard }
                ], Body: Expr.Literal { Value: Atom { Name: "false" } }
                }
            ])
            {
                return false;
            }

            var modules = new SortedDictionary<string, SortedDictionary<string, SortedSet<int>>>(StringComparer.Ordinal);
            var seen = new HashSet<(string Module, string Name, int Arity)>();
            foreach (Clause clause in function.Clauses.SkipLast(1))
            {
                if (clause is not
                    {
                        Guard: null,
                        Patterns: [
                            Pattern.Literal { Value: Atom moduleKey },
                            Pattern.Literal { Value: Atom nameKey },
                            Pattern.Literal { Value: Integer arity }
                        ],
                        Body: Expr.Literal { Value: Atom { Name: "true" or "false" } result }
                    }
                    || arity.Value < 0 || arity.Value > BeamWire.MaximumArity)
                {
                    return false;
                }
                if (!seen.Add((moduleKey.Name, nameKey.Name, (int)arity.Value)) || result.Name == "false")
                {
                    continue;
                }
                if (!modules.TryGetValue(moduleKey.Name, out var names))
                {
                    names = new(StringComparer.Ordinal);
                    modules.Add(moduleKey.Name, names);
                }
                if (!names.TryGetValue(nameKey.Name, out var arities))
                {
                    arities = [];
                    names.Add(nameKey.Name, arities);
                }
                arities.Add((int)arity.Value);
            }
            if (modules.Count == 0 || modules.Values.Any(names => names.Count < 2))
            {
                return false;
            }

            // OTP emits module and name blocks in descending order and keeps the last copy of a shared block.
            var anchors = new Dictionary<string, (string Module, string Name, SortedSet<int> Arities)>(StringComparer.Ordinal);
            foreach (var (module, names) in modules)
            {
                foreach (var (name, arities) in names)
                {
                    anchors.TryAdd(ArityKey(arities), (module, name, arities));
                }
            }

            var moduleLabels = new Dictionary<string, int>(StringComparer.Ordinal);
            var arityLabels = new Dictionary<string, int>(StringComparer.Ordinal);
            int multiRemaining = anchors.Values.Count(anchor => anchor.Arities.Count > 1);
            int success = 0;
            var schedule = new List<(string Module, string? Key)>();
            foreach (var (module, names) in modules.Reverse())
            {
                moduleLabels.Add(module, modules.Count == 1 ? 0 : Label());
                schedule.Add((module, null));
                foreach (var (name, arities) in names.Reverse())
                {
                    string key = ArityKey(arities);
                    var anchor = anchors[key];
                    if (anchor.Module != module || anchor.Name != name)
                    {
                        continue;
                    }
                    arityLabels.Add(key, Label());
                    schedule.Add((module, key));
                    if (arities.Count > 1 && --multiRemaining == 0)
                    {
                        success = Label();
                    }
                }
            }
            int failure = Label();
            if (modules.Count == 1)
            {
                owner.EmitAtomTest(0, modules.First().Key, failure);
            }
            else
            {
                EmitAritySelect(0, modules.Count, failure);
                foreach (string module in modules.Keys)
                {
                    owner.Operand(AtomTag, owner.Intern(module));
                    owner.Operand(LabelTag, moduleLabels[module]);
                }
            }

            foreach (var (module, key) in schedule)
            {
                if (key is null)
                {
                    if (modules.Count > 1)
                    {
                        Mark(moduleLabels[module]);
                    }
                    var names = modules[module];
                    EmitAritySelect(1, names.Count, failure);
                    foreach (var (name, arities) in names)
                    {
                        owner.Operand(AtomTag, owner.Intern(name));
                        owner.Operand(LabelTag, arityLabels[ArityKey(arities)]);
                    }
                    continue;
                }

                int label = arityLabels[key];
                Mark(label);
                var values = anchors[key].Arities;
                if (values.Count == 1)
                {
                    EmitArityBooleanTest(2, values.Min);
                    continue;
                }

                EmitAritySelect(2, values.Count, failure);
                foreach (int arity in values)
                {
                    owner.Operand(BeamWire.IntegerTag, arity);
                    owner.Operand(LabelTag, success);
                }
                if (label + 1 == success)
                {
                    Mark(success);
                    owner.EmitConstant(Term.A("true"), 0);
                    owner.instructions.WriteByte(Return);
                }
            }

            Mark(failure);
            owner.EmitConstant(Term.A("false"), 0);
            owner.instructions.WriteByte(Return);

            return true;

            static string ArityKey(IEnumerable<int> arities) => string.Join(",", arities);
        }

        private bool TryEmitAtomArityDispatch(FunctionDefinition function)
        {
            if (function.Clauses is not [_, _, ..])
            {
                return false;
            }

            Clause fallback = function.Clauses[^1];
            Expr.Call? tail = null;
            bool guardedFalse = false;
            if (fallback.Patterns is [Pattern.Variable name, Pattern.Variable arity]
                && name.Name != VariableScopeNames.Wildcard && arity.Name != VariableScopeNames.Wildcard
                && name.Name != arity.Name)
            {
                tail = fallback is
                {
                    Guard: null,
                    Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable first, Expr.Variable second] } call
                }
                    && first.Name == name.Name && second.Name == arity.Name && entries.ContainsKey((call.Function, 2))
                    ? call
                    : null;
                guardedFalse = fallback is
                {
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.AndAlso,
                        Left: Expr.Call atomGuard,
                        Right: Expr.Call integerGuard
                    },
                    Body: Expr.Literal { Value: Atom { Name: "false" } }
                }
                    && MatchesDispatchGuard(atomGuard, IsAtom, name.Name)
                    && MatchesDispatchGuard(integerGuard, IsInteger, arity.Name);
            }

            bool booleanDefault = fallback is
            {
                Guard: null,
                Patterns: [Pattern.Variable firstDefault, Pattern.Variable secondDefault],
                Body: Expr.Literal { Value: Atom { Name: "false" } }
            } && (firstDefault.Name == VariableScopeNames.Wildcard || firstDefault.Name != secondDefault.Name);
            bool hasFallback = tail is not null || guardedFalse || booleanDefault;
            var keys = new SortedDictionary<Atom, (Atom Result, SortedSet<int> Arities)>(Comparer<Atom>.Create(
                (left, right) => TermOrder.Compare(left, right, exact: true)
            ));
            foreach (Clause clause in function.Clauses.SkipLast(hasFallback ? 1 : 0))
            {
                if (clause is not
                    {
                        Guard: null,
                        Patterns: [Pattern.Literal { Value: Atom key }, Pattern.Literal { Value: Integer value }],
                        Body: Expr.Literal { Value: Atom result }
                    }
                    || (guardedFalse || booleanDefault) && result.Name != "true"
                    || value.Value < 0 || value.Value > BeamWire.MaximumArity)
                {
                    return false;
                }

                if (!keys.TryGetValue(key, out var entry))
                {
                    entry = (result, []);
                    keys.Add(key, entry);
                }
                else if (!entry.Result.Equals(result))
                {
                    return false;
                }

                entry.Arities.Add((int)value.Value);
            }

            // Blocks are laid out in reverse atom order. Equivalent arity tests keep the final block.
            var groups = keys.GroupBy(key => (key.Value.Result, Arities: string.Join(",", key.Value.Arities)))
                .Reverse().ToArray();
            var results = groups.Where(group => !booleanDefault || group.First().Value.Arities.Count > 1)
                .GroupBy(group => group.Key.Result)
                .ToDictionary(result => result.Key, result => (Last: result.Last(), Count: result.Count()));
            int functionInfo = owner.nextLabel - 2;
            var labels = new Dictionary<(Atom Result, string Arities), int>();
            var successLabels = new Dictionary<Atom, int>();
            foreach (var group in groups)
            {
                if (keys.Count > 1)
                {
                    labels.Add(group.Key, Label());
                }

                if (results.TryGetValue(group.Key.Result, out var result)
                    && group == result.Last && (result.Count > 1 || group.First().Value.Arities.Count > 1))
                {
                    successLabels.Add(group.Key.Result, Label());
                }
            }

            int failure = hasFallback ? Label() : functionInfo;
            if (keys.Count == 1)
            {
                owner.EmitAtomTest(0, keys.First().Key.Name, failure);
            }
            else
            {
                EmitAritySelect(0, keys.Count, failure);
                foreach (var (key, entry) in keys)
                {
                    owner.Operand(AtomTag, owner.Intern(key.Name));
                    owner.Operand(LabelTag, labels[(entry.Result, string.Join(",", entry.Arities))]);
                }
            }

            foreach (var group in groups)
            {
                if (keys.Count > 1)
                {
                    Mark(labels[group.Key]);
                }

                var values = group.First().Value.Arities;
                if (booleanDefault && values.Count == 1)
                {
                    EmitArityBooleanTest(1, values.Min);
                    continue;
                }

                Atom result = group.Key.Result;
                bool returnsHere = group == results[result].Last;
                int success = successLabels.GetValueOrDefault(result);
                if (values.Count == 1)
                {
                    owner.Op(ExactEqualTest, LabelTag, failure);
                    owner.Operand(XRegisterTag, 1);
                    owner.Operand(BeamWire.IntegerTag, values.Min);
                    if (!returnsHere)
                    {
                        JumpTo(success);
                    }
                }
                else
                {
                    EmitAritySelect(1, values.Count, failure);
                    foreach (int value in values)
                    {
                        owner.Operand(BeamWire.IntegerTag, value);
                        owner.Operand(LabelTag, success);
                    }
                }

                if (returnsHere)
                {
                    if (success != 0)
                    {
                        Mark(success);
                    }

                    owner.EmitConstant(result, 0);
                    owner.instructions.WriteByte(Return);
                }
            }

            if (!hasFallback)
            {
                return true;
            }

            Mark(failure);
            if (tail is not null)
            {
                EmitRegisterTailTarget(tail, 2);
            }
            else
            {
                if (guardedFalse)
                {
                    owner.Op(IsAtom, LabelTag, functionInfo);
                    owner.Operand(XRegisterTag, 0);
                    owner.Op(IsInteger, LabelTag, functionInfo);
                    owner.Operand(XRegisterTag, 1);
                }

                owner.EmitConstant(Term.A("false"), 0);
                owner.instructions.WriteByte(Return);
            }

            return true;
        }

        private bool MatchesDispatchGuard(Expr.Call call, byte opcode, string variable) =>
            call is { DynamicRemote: false, Arguments: [Expr.Variable argument] }
            && argument.Name == variable && owner.ResolvesErlangBif(call) && TypeGuardOpcode(call) == opcode;

        private void EmitAritySelect(int register, int count, int failure)
        {
            owner.Op(SelectValue, XRegisterTag, register);
            owner.Operand(LabelTag, failure);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, count * 2);
        }

        private void EmitArityBooleanTest(int register, int value)
        {
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.ExactEqual, 2));
            owner.Operand(XRegisterTag, register);
            owner.Operand(BeamWire.IntegerTag, value);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(Return);
        }
    }
}
