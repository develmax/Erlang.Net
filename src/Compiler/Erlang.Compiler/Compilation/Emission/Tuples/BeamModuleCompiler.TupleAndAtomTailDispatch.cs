using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record NestedTagAction(
            Atom? Selector,
            Expr.Call Build,
            Term Prefix,
            Atom First,
            Expr.Call Consume,
            Expr.Call? Transform,
            Atom? Second,
            Expr.Call? Forward,
            Term? Result
        );

        private sealed record AppendContinuation(
            Expr.Call Prepare,
            Expr.Call Start,
            Expr.Call Finish,
            Term Prefix,
            Term? Suffix,
            Term Head,
            Term Last,
            int SourceLine
        );

        private bool TryEmitNestedTagActions(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Pattern.Variable context, Pattern.Variable pair, Pattern.Variable target],
                        Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match { Pattern: Pattern.Variable key, Value: Expr.Literal constant },
                        Expr.Match
                            {
                                Pattern: Pattern.Tuple { Items: [Pattern.Variable unused, Pattern.Variable item] },
                                Value: Expr.Variable source
                            } match,
                        Expr.Case { Value: Expr.Variable selected, Clauses: var arms }
                    ]
                        }
                    }]
                || source.Name != pair.Name || selected.Name != item.Name || arms.Count < 4
                || !DistinctBindings(
                    context,
                    pair,
                    target,
                    key,
                    unused,
                    item
                )
                || arms[^2] is not
                {
                    Guard: null, Patterns: [Pattern.Tuple
                    { Items: [Pattern.Variable outer, Pattern.Variable ignored, Pattern.Variable payload] }]
                }
                || arms[^1] is not { Guard: null, Patterns: [Pattern.Variable fallback] } || !IsWildcard(fallback))
            {
                return false;
            }

            Pattern.Variable[] bound = [context, pair, target, key, unused, item];
            if (ReadAppendContinuation(
                arms[^2],
                [.. bound, outer, ignored, payload],
                context,
                target,
                payload,
                outer
            ) is not { } grouped
                || ReadAppendContinuation(
                    arms[^1],
                    bound,
                    context,
                    target,
                    pair,
                    null
                ) is not { } other)
            {
                return false;
            }

            var groups = new SortedDictionary<Term, List<NestedTagAction>>(MapExpressionKeyOrder);
            foreach (var arm in arms.SkipLast(2))
            {
                if (arm is not
                    {
                        Guard: null, Patterns: [Pattern.Tuple
                        {
                            Items: [
                            Pattern.Literal { Value: Atom tag }, Pattern.Variable skip,
                            Pattern.Tuple { Items: [Pattern.Variable left, var discriminator, Pattern.Variable right] }
                        ]
                        }],
                        Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match
                            {
                                Pattern: Pattern.Variable result, Value: Expr.Call
                                {
                                    Arguments: [Expr.Variable size, Expr.Literal prefix, Expr.Variable first, Expr.Variable arg]
                                } build
                            },
                            Expr.Call
                            {
                                Arguments: [Expr.Variable destination, Expr.Variable amount, Expr.List list]
                            } consume, ..]
                        } sequence
                    }
                    || !DistinctBindings([.. bound, skip, left, right, result])
                    || size.Name != key.Name || first.Name != left.Name || arg.Name != context.Name
                    || destination.Name != target.Name || amount.Name != key.Name
                    || list.Items is not [Expr.Tuple { Items: [Expr.Literal { Value: Atom header }, Expr.Variable name] }, ..]
                    || name.Name != result.Name || !Ordinary(build) || !Ordinary(consume))
                {
                    return false;
                }

                if (!groups.TryGetValue(tag, out var actions))
                {
                    actions = [];
                    groups.Add(tag, actions);
                }

                // A variable discriminator closes this group. An earlier wildcard
                // or overlapping key would require preserving the source order.
                if (actions.Count > 0 && actions[^1].Selector is null)
                {
                    return false;
                }

                Atom? selector = null;
                Atom? second = null;
                Expr.Call? transform = null;
                Expr.Call? forward = null;
                var returned = (sequence.Items.Last() as Expr.Literal)?.Value;
                if (discriminator is Pattern.Literal { Value: Atom choice }
                    && actions.All(action => !choice.Equals(action.Selector))
                    && list is { Items.Count: 1, Tail: Expr.Call { Arguments: [Expr.Variable element] } convert }
                    && element.Name == right.Name && Ordinary(convert)
                    && sequence.Items.Count == (returned is null ? 2 : 3))
                {
                    selector = choice;
                    transform = convert;
                }
                else if (discriminator is Pattern.Variable middle
                    && DistinctBindings([.. bound, skip, left, middle, right, result])
                    && sequence.Items.Count == 3 && list.Tail is null)
                {
                    if (list.Items is [_, Expr.Tuple { Items: [Expr.Literal { Value: Atom data }, Expr.Variable field] }]
                        && field.Name == right.Name && returned is not null)
                    {
                        second = data;
                    }
                    else if (actions.Count == 0 && list.Items.Count == 1
                        && sequence.Items[^1] is Expr.Call
                        {
                            Arguments: [Expr.Variable receiver, Expr.Variable a, Expr.Variable b]
                        } outgoing && receiver.Name == target.Name && a.Name == middle.Name && b.Name == right.Name
                        && Ordinary(outgoing))
                    {
                        forward = outgoing;
                    }
                    else
                    {
                        return false;
                    }
                }
                else
                {
                    return false;
                }

                actions.Add(new(
                    selector,
                    build,
                    prefix.Value,
                    header,
                    consume,
                    transform,
                    second,
                    forward,
                    returned
                ));
            }

            if (groups.Count < 2 || groups.Values.Any(actions => actions[^1].Selector is not null))
            {
                return false;
            }

            int malformed = Label();
            int general = Label();
            int rest = Label();
            EmitTupleShapeTest(
                XRegisterTag,
                1,
                2,
                malformed
            );
            owner.EmitTuplePart(1, 1, 3);
            EmitTupleShapeTest(
                XRegisterTag,
                3,
                3,
                general
            );
            owner.EmitTuplePart(3, 0, 1);
            owner.EmitTuplePart(3, 2, 3);
            var cases = groups.Reverse().Select(group => (group.Key, Actions: group.Value, Target: Label())).ToArray();
            EmitAritySelect(1, cases.Length, rest);
            foreach (var branch in cases.Reverse())
            {
                owner.LiteralOperand(branch.Key);
                owner.Operand(LabelTag, branch.Target);
            }

            foreach (var branch in cases)
            {
                Mark(branch.Target);
                EmitTupleShapeTest(
                    XRegisterTag,
                    3,
                    3,
                    rest
                );
                bool projected = branch.Actions.Count > 1;
                if (projected)
                {
                    owner.EmitTuplePart(3, 0, 1);
                    owner.EmitTuplePart(3, 1, 4);
                    owner.EmitTuplePart(3, 2, 3);
                    var choices = branch.Actions.SkipLast(1).OrderByDescending(a => a.Selector!, MapExpressionKeyOrder)
                        .Select(action => (Action: action, Target: branch.Actions.Count == 2 ? 0 : Label())).ToArray();
                    int unclassified = Label();
                    if (choices.Length == 1)
                    {
                        owner.EmitAtomTest(4, choices[0].Action.Selector!.Name, unclassified);
                    }
                    else
                    {
                        EmitAritySelect(4, choices.Length, unclassified);
                        foreach (var option in choices.Reverse())
                        {
                            owner.LiteralOperand(option.Action.Selector!);
                            owner.Operand(LabelTag, option.Target);
                        }
                    }

                    foreach (var option in choices)
                    {
                        if (choices.Length > 1)
                        {
                            Mark(option.Target);
                        }

                        EmitNestedTagAction(option.Action, constant.Value, true);
                    }

                    Mark(unclassified);
                }

                EmitNestedTagAction(branch.Actions[^1], constant.Value, projected);
            }

            Mark(rest);
            EmitAppendContinuation(grouped);
            Mark(general);
            EmitAppendContinuation(other);
            Mark(malformed);
            var at = location;
            owner.EmitArithmeticLine(match.SourceLine, ref at);
            owner.Op(BadMatch, XRegisterTag, 1);

            return true;

            bool Ordinary(Expr.Call call) => TryResolveOrdinaryCallTarget(call, out string? module)
                && (module is null || !IsTrappingTailBif(module, call.Function, call.Arguments.Count));
        }

        private void EmitNestedTagAction(NestedTagAction action, Term key, bool projected)
        {
            const int frame = 2;
            EmitFrameAllocation(4, frame);
            if (projected || action.Forward is not null)
            {
                SaveOutgoingX(3, 0);
            }

            SaveOutgoingX(2, 1);
            if (projected)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    2
                );
            }
            else
            {
                owner.EmitTuplePart(3, 0, 2);
                if (action.Forward is null)
                {
                    owner.Op(GetTupleElement, XRegisterTag, 3);
                    owner.Operand(BeamWire.UnsignedTag, 2);
                    owner.Operand(YRegisterTag, 0);
                }
            }

            owner.EmitConstant(action.Prefix, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                3
            );
            owner.EmitConstant(key, 0);
            var at = EmitBranchCall(action.Build, location);
            const int pairCell = 5;
            if (action.Transform is { } transform)
            {
                owner.Op(Swap, YRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                at = EmitBranchCall(transform, at);
                EmitOwnedRecordHeap(pairCell, 1);
                Pair(1, action.First, YRegisterTag);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 2);
            }
            else
            {
                EmitOwnedRecordHeap(action.Second is null ? pairCell : pairCell * 2, 1);
                if (action.Second is { } data)
                {
                    Pair(1, data, YRegisterTag);
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 1);
                }

                Pair(0, action.First, XRegisterTag);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), action.Second is null ? null : 1, 2);
            }

            owner.EmitConstant(key, 1);
            ReloadOutgoingY(1, 0);
            if (action.Result is not null)
            {
                EmitRangeTrim(frame, 0);
                EmitBranchCall(action.Consume, at);
                owner.EmitConstant(action.Result, 0);
                owner.EmitFrameReturn(0);
            }
            else
            {
                var tail = action.Consume;
                if (action.Forward is { } next)
                {
                    at = EmitBranchCall(action.Consume, at);
                    owner.EmitTuplePart(
                        0,
                        1,
                        1,
                        YRegisterTag
                    );
                    owner.EmitTuplePart(
                        0,
                        2,
                        2,
                        YRegisterTag
                    );
                    ReloadOutgoingY(1, 0);
                    tail = next;
                }

                EmitPreparedFrameTail(new EntryCall(
                    tail,
                    ResolveActionModule(tail),
                    [],
                    []
                ), at, frame);
            }

            void Pair(int destination, Atom tag, int registerTag) =>
                owner.EmitTagMatchTuple(destination, (AtomTag, owner.Intern(tag.Name)), (registerTag, 0));
        }

        private AppendContinuation? ReadAppendContinuation(
            Clause clause,
            Pattern.Variable[] bound,
            Pattern.Variable context,
            Pattern.Variable target,
            Pattern.Variable last,
            Pattern.Variable? tag
        )
        {
            if (clause.Body is not Expr.Sequence
                {
                    Items: [
                        Expr.Match
                    {
                        Pattern: Pattern.Variable resolved,
                        Value: Expr.Call { Arguments: [Expr.Variable source] } prepare
                    },
                        Expr.Call start,
                        Expr.Call
                    {
                        Arguments: [Expr.Variable destination,
                            Expr.Binary
                        {
                            Operator: ErlangOperators.Append, Left: Expr.Literal { Value: Cons { Tail: Nil } head },
                            Right: Expr.Binary
                            {
                                Operator: ErlangOperators.Append,
                                Left: Expr.Variable modifier, Right: Expr.Literal suffix
                            } append
                        },
                            Expr.List { Items: [Expr.Variable argument], Tail: null }]
                    } finish]
                }
                || !DistinctBindings([.. bound, resolved])
                || source.Name != target.Name || destination.Name != target.Name
                || modifier.Name != resolved.Name || argument.Name != last.Name
                || !TryResolveOrdinaryCallTarget(prepare, out _)
                || !TryResolveOrdinaryCallTarget(start, out _)
                || !TryResolveOrdinaryCallTarget(finish, out var remote)
                || remote is not null && IsTrappingTailBif(remote, finish.Function, finish.Arguments.Count))
            {
                return null;
            }

            if (tag is null && start.Arguments is [Expr.Literal literal,
                Expr.List { Items: [Expr.Variable single], Tail: null }] && single.Name == context.Name)
            {
                return new(
                    prepare,
                    start,
                    finish,
                    literal.Value,
                    null,
                    head.Head,
                    suffix.Value,
                    append.SourceLine
                );
            }

            if (tag is not null && start.Arguments is [Expr.Variable receiver,
                Expr.Binary
                {
                    Operator: ErlangOperators.Append, Left: Expr.Literal { Value: Cons } prefix,
                    Right: Expr.Binary
                    {
                        Operator: ErlangOperators.Append, Left: Expr.Variable input, Right: Expr.Literal tail
                    }
                },
                Expr.List { Items: [Expr.Variable label, Expr.Variable date], Tail: null }]
                && receiver.Name == target.Name && input.Name == resolved.Name
                && label.Name == tag.Name && date.Name == context.Name)
            {
                return new(
                    prepare,
                    start,
                    finish,
                    prefix.Value,
                    tail.Value,
                    head.Head,
                    suffix.Value,
                    append.SourceLine
                );
            }

            return null;
        }

        private string? ResolveActionModule(Expr.Call call)
        {
            TryResolveOrdinaryCallTarget(call, out string? module);

            return module;
        }

        private void EmitAppendContinuation(AppendContinuation plan)
        {
            bool tagged = plan.Suffix is not null;
            int device = tagged ? 1 : 0;
            if (tagged)
            {
                EmitGeneralFrame(4, 4, 5);
                SaveOutgoingX(1, 1);
                SaveOutgoingX(3, 2);
                SaveOutgoingX(2, 3);
                SaveOutgoingX(0, 4);
            }
            else
            {
                EmitFrameAllocation(3, 3);
                SaveOutgoingX(2, 0);
                SaveOutgoingX(1, 1);
                SaveOutgoingX(0, 2);
            }

            owner.MoveToX0(XRegisterTag, 2);
            var at = EmitBranchCall(plan.Prepare, location);
            if (plan.Suffix is { } suffix)
            {
                SaveOutgoingX(0, 0);
                owner.EmitConstant(suffix, 1);
                owner.EmitCallLine(plan.Start, at);
                Call(ErlangModuleNames.Module, ErlangOperators.Append, 2);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(plan.Prefix, 0);
                Call(ErlangModuleNames.Module, ErlangOperators.Append, 2);
                EmitOwnedRecordHeap(4, 1);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 4), null, 1);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 1), 1, 2);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    4
                );
                EmitRangeTrim(2, 3);
                ReloadOutgoingY(device, 0);
                at = CallLocation(plan.Start, at);
            }
            else
            {
                EmitOwnedRecordHeap(2, 1);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 2), null, 1);
                SaveOutgoingX(0, 2);
                owner.EmitConstant(plan.Prefix, 0);
            }

            at = EmitBranchCall(plan.Start, at);
            owner.EmitConstant(plan.Last, 1);
            ReloadOutgoingY(2, 0);
            EmitFrameInitialization(2, 3);
            owner.EmitArithmeticLine(plan.SourceLine, ref at);
            Call(ErlangModuleNames.Module, ErlangOperators.Append, 2);
            EmitOwnedRecordHeap(4, 1);
            EmitBranchCons(() => owner.LiteralOperand(plan.Head), 0, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, tagged ? 0 : 1), null, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(device, 0);
            EmitPreparedFrameTail(new EntryCall(
                plan.Finish,
                ResolveActionModule(plan.Finish),
                [],
                []
            ), at, 3);
        }

        private bool TryEmitTaggedAndLiteralReturns(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || function.Arity != 1 || function.Clauses.Count < 4
                || function.Clauses[0] is not
                {
                    Guard: null,
                    Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable field] }],
                    Body: Expr.Call { Arguments: [Expr.Variable forwarded] } unwrap
                }
                || field.Name == VariableScopeNames.Wildcard || field.Name != forwarded.Name
                || ReadEntryCall(unwrap, [field.Name]) is not { Module: null } tupleTail
                || function.Clauses[^1] is not
                {
                    Guard: null,
                    Patterns: [Pattern.Variable { Name: not VariableScopeNames.Wildcard } input],
                    Body: Expr.Call { Arguments: [Expr.Call producer] } tail
                }
                || ReadEntryCall(producer, [input.Name], allowConstructedArgument: true) is not
                { ConstructedArgument: { } constructed } first
                || !TryResolveOrdinaryCallTarget(tail, out string? target)
                || target is not null && IsTrappingTailBif(target, tail.Function, 1))
            {
                return false;
            }

            var cases = new SortedDictionary<Atom, Term>(Comparer<Atom>.Create(CompareAtoms));
            foreach (Clause clause in function.Clauses.Skip(1).SkipLast(1))
            {
                if (clause is not { Guard: null, Patterns: [Pattern.Literal { Value: Atom key }] }
                    || !AttributeLiteral.TryNormalizeConstant(clause.Body, out Term constant)
                    || !cases.TryAdd(key, constant))
                {
                    return false;
                }
            }

            // The tag failure is already known to be a tuple. Only the
            // non-tuple edge can enter the atom column. Both retain X0.
            int atoms = Label();
            var branches = cases.Reverse().Select(pair => (pair.Key, pair.Value, Label: Label())).ToArray();
            int fallback = Label();
            owner.Op(IsTuple, LabelTag, atoms);
            owner.Operand(XRegisterTag, 0);
            EmitDetailRecordTest(
                0,
                2,
                tag,
                fallback,
                TupleTypeBits
            );
            owner.EmitTuplePart(0, 1, 0);
            EmitDispatchTail(tupleTail);
            Mark(atoms);
            owner.EmitMembershipSelect(
                0,
                fallback,
                branches.Reverse().Select(branch => ((Term)branch.Key, branch.Label))
            );
            foreach (var branch in branches)
            {
                Mark(branch.Label);
                owner.EmitLiteralReturn(branch.Value);
            }

            Mark(fallback);
            EmitFrameAllocation(1, 0, constructed.HeapWords);
            EmitEntryCall(first);
            EmitPreparedFrameTail(
                new EntryCall(
                    tail,
                    target,
                    [],
                    []
                ),
                CallLocation(producer, location),
                0
            );

            return true;
        }

        private bool TryEmitTupleAndAtomTailDispatch(FunctionDefinition function, int functionInfo)
        {
            var clauses = function.Clauses;
            if (clauses.Count < 4 || function.Arity == 0
                || clauses[^1] is not { Guard: null } fallback
                || !HasUnconditionalParameters(fallback)
                || clauses[^2].Patterns[0] is not Erlang.Pattern.Tuple tuple
                || !HasTupleTag(tuple, out Atom tag)
                || !tuple.Items.Skip(1).All(field =>
                    field is Erlang.Pattern.Any or Erlang.Pattern.Variable { Name: VariableScopeNames.Wildcard })
                || ReadDispatchTail(clauses[^2]) is not { } tupleTail)
            {
                return false;
            }

            var cases = new Dictionary<Atom, EntryCall>();
            foreach (Clause clause in clauses.Take(clauses.Count - 2))
            {
                if (clause.Patterns[0] is not Erlang.Pattern.Literal { Value: Atom key }
                    || ReadDispatchTail(clause) is not { } tail || !cases.TryAdd(key, tail))
                {
                    return false;
                }
            }

            int atomBranch = Label();
            var branches = cases.OrderByDescending(pair => pair.Key,
                    Comparer<Atom>.Create((left, right) => TermOrder.Compare(left, right, exact: true)))
                .Select(pair => (pair.Key, pair.Value, Label: Label())).ToArray();
            int failure = Label();

            owner.Op(IsTuple, LabelTag, atomBranch);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsTaggedTuple, LabelTag, failure);
            owner.EmitTypedRegister(0, TupleTypeBits);
            owner.Operand(BeamWire.UnsignedTag, tuple.Items.Count);
            owner.LiteralOperand(tag);
            EmitDispatchTail(tupleTail);

            Mark(atomBranch);
            owner.Op(SelectValue, XRegisterTag, 0);
            owner.Operand(LabelTag, failure);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, branches.Length * 2);
            foreach (var branch in branches.Reverse())
            {
                owner.LiteralOperand(branch.Key);
                owner.Operand(LabelTag, branch.Label);
            }

            foreach (var branch in branches)
            {
                Mark(branch.Label);
                EmitDispatchTail(branch.Value);
            }

            Mark(failure);
            if (ReadDispatchTail(fallback) is { } tailFallback)
            {
                EmitDispatchTail(tailFallback);
            }
            else
            {
                EmitGeneralFunction(function with { Clauses = [fallback] }, functionInfo);
            }

            return true;
        }

        private EntryCall? ReadDispatchTail(Clause clause)
        {
            if (clause.Guard is not null || clause.Body is not Expr.Call call
                || clause.Patterns.Skip(1).Any(pattern => pattern is not Erlang.Pattern.Variable)
                || !HasUnconditionalParameters(clause with
                {
                    Patterns = clause.Patterns.Skip(1).ToArray()
                }))
            {
                return null;
            }

            var parameters = clause.Patterns.Select(pattern => pattern is Erlang.Pattern.Variable variable
                ? variable.Name
                : VariableScopeNames.Wildcard).ToArray();

            return ReadEntryCall(call, parameters, allowControlTransfer: true) is { Module: null } tail ? tail : null;
        }

        private void EmitDispatchTail(EntryCall tail)
        {
            EmitEntryCallArguments(tail);
            var call = tail.Call;
            owner.Op(TailLocalCall, BeamWire.UnsignedTag, call.Arguments.Count);
            owner.Operand(LabelTag, entries[(call.Function, call.Arguments.Count)]);
        }
    }
}
