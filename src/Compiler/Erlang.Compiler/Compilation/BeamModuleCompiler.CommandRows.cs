using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitOwnedCommandRows(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || function.Arity != 2 || !CanUseEntryTypeFacts()
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses.SelectMany(clause => LocalFunctionEntries.Walk(clause.Body))
                    .OfType<Expr.RecordUpdate>().FirstOrDefault() is not { } shape)
            {
                return false;
            }

            var atoms = new Dictionary<Atom, Action>();
            var pairs = new Dictionary<Atom, Action>();
            var replacements = new Dictionary<Atom, Expr.RecordUpdate>();
            Action? nested = null;
            Expr.Case? cause = null;
            int join = 0;
            int reject = 0;
            bool sharesReturn = false;
            foreach (var row in function.Clauses)
            {
                if (row is not { Guard: null, Patterns: [var head, Erlang.Pattern.Variable state] }
                    || IsWildcard(state))
                {
                    return false;
                }

                switch (head)
                {
                    case Erlang.Pattern.Literal { Value: Atom tag }:
                        if (ReadEffect(state, row.Body) is not { } effect || !atoms.TryAdd(tag, effect))
                        {
                            return false;
                        }
                        break;
                    case Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom command }, Erlang.Pattern.Variable payload] }:
                        if (!DistinctBindings(state, payload)
                            || ReadPair(state, payload, row.Body) is not { } apply || !pairs.TryAdd(command, apply))
                        {
                            return false;
                        }
                        if (row.Body is Expr.RecordUpdate direct)
                        {
                            replacements.Add(command, direct);
                        }
                        break;
                    case Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom key },
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right] },
                        Erlang.Pattern.Variable selector]
                    }:
                        if (nested != null || !DistinctBindings(
                            state,
                            left,
                            right,
                            selector
                        )
                            || row.Body is not Expr.Sequence
                            {
                                Items: [
                                Expr.Match { Pattern: var ignored, Value: Expr.Case { Value: Expr.Variable value } decision },
                                Expr.Variable retained]
                            }
                            || !IsWildcard(ignored) || value.Name != selector.Name || retained.Name != state.Name
                            || ReadNested(
                                decision,
                                key,
                                state,
                                left,
                                right,
                                selector
                            ) is not { } choose)
                        {
                            return false;
                        }
                        cause = decision;
                        nested = choose;
                        break;
                    default:
                        return false;
                }
            }
            if (pairs.Count >= 2 && replacements.Count == function.Clauses.Count
                && shape.Arity < RecordUpdateArityLimit
                && replacements.Values.All(update => update.FailureSourceLine > 0))
            {
                // A missing tag fails the function clause. Record validation
                // belongs to the selected arm and must retain its own line.
                bool proven = HasProvenRecordInput(
                    function,
                    1,
                    shape.Name,
                    shape.Arity
                );
                var badRecords = new List<(int Target, Expr.RecordUpdate Update)>();
                var arms = new Dictionary<Atom, Action>();
                foreach (var (key, update) in replacements)
                {
                    arms.Add(
                        key,
                        () =>
                    {
                        if (!proven)
                        {
                            int target = Label();
                            badRecords.Add((target, update));
                            owner.EmitRecordTest(
                                target,
                                XRegisterTag,
                                1,
                                Term.A(update.Name),
                                update.Arity
                            );
                        }

                        Write(update, false);
                    }
                    );
                }

                EmitTupleShapeTest(
                    XRegisterTag,
                    0,
                    2,
                    failure
                );
                owner.EmitTuplePart(0, 0, 2);
                owner.EmitTuplePart(0, 1, 3);
                Dispatch(arms, 2, failure);
                foreach (var (target, update) in badRecords)
                {
                    Mark(target);
                    owner.EmitLine(new BeamSourceLocation(update.FailureSourceFile ?? location.File, update.FailureSourceLine));
                    owner.Op(BadRecord, XRegisterTag, 1);
                }

                return true;
            }

            if (nested is null || cause is null || !sharesReturn || pairs.Count < 2 || atoms.Count < 2
                || !HasProvenRecordInput(
                    function,
                    1,
                    shape.Name,
                    shape.Arity
                ))
            {
                return false;
            }

            int triple = Label();
            int pair = Label();
            int atom = Label();
            join = Label();
            reject = Label();
            owner.EmitTupleArityDispatch(failure, [(2, pair), (3, triple)], typeFailure: atom);
            Mark(triple);
            nested();
            Mark(pair);
            owner.EmitTuplePart(0, 0, 2);
            owner.EmitTuplePart(0, 1, 3);
            Dispatch(pairs, 2, failure);
            Mark(atom);
            Dispatch(atoms, 0, failure);
            Mark(reject);
            owner.EmitLine(CaseSourceLocation(cause) ?? location);
            owner.Op(CaseEnd, XRegisterTag, 0);

            return true;

            void Dispatch(Dictionary<Atom, Action> rows, int register, int fallback)
            {
                var targets = rows.OrderByDescending(entry => entry.Key, Comparer<Atom>.Create(CompareAtoms))
                    .Select(entry => (entry.Key, entry.Value, Target: Label())).ToArray();
                owner.EmitMembershipSelect(register, fallback, targets.Reverse().Select(item => ((Term)item.Key, item.Target)));
                foreach (var target in targets)
                {
                    Mark(target.Target);
                    target.Value();
                }
            }

            bool Reads(Expr.RecordAccess field, Erlang.Pattern.Variable state) =>
                field.Name == shape.Name && field.Arity == shape.Arity
                && field.Value is Expr.Variable input && input.Name == state.Name;

            bool Writes(Expr.RecordUpdate update, Erlang.Pattern.Variable state, Erlang.Pattern.Variable variable) =>
                update.Name == shape.Name && update.Arity == shape.Arity && update.Value is Expr.Variable source
                && source.Name == state.Name && update.Fields is [{ Value: Expr.Variable result }] && result.Name == variable.Name;

            void SaveState(int live)
            {
                EmitFrameAllocation(live, 1);
                SaveOutgoingX(1, 0);
            }

            void Keep()
            {
                ReloadOutgoingY(0, 0);
                owner.EmitFrameReturn(1);
            }

            void Write(Expr.RecordUpdate update, bool framed)
            {
                EmitOwnedRecordHeap(shape.Arity + 1, framed ? 1 : 4);
                EmitOwnedRecordUpdate(
                    shape.Arity,
                    framed ? YRegisterTag : XRegisterTag,
                    framed ? 0 : 1,
                    0,
                    [(update.Fields[0].Index, XRegisterTag, framed ? 0 : 3, null)]
                );
                if (framed)
                {
                    owner.EmitFrameReturn(1);
                }
                else
                {
                    owner.instructions.WriteByte(Return);
                }
            }

            Action? ReadPair(Erlang.Pattern.Variable state, Erlang.Pattern.Variable payload, Expr body)
            {
                if (body is Expr.RecordUpdate update && Writes(update, state, payload))
                {
                    return () => Write(update, false);
                }
                if (body is Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable value,
                            Value: Expr.Call { Arguments: [Expr.RecordAccess field, Expr.Variable use] } action
                        },
                        Expr.RecordUpdate set]
                    }
                    && Reads(field, state) && use.Name == payload.Name && DistinctBindings(state, payload, value)
                    && Writes(set, state, value) && TryResolveOrdinaryCallTarget(action, out _))
                {
                    return () =>
                    {
                        SaveState(4);
                        owner.EmitTuplePart(1, field.Index, 0);
                        owner.MoveRegister(
                            XRegisterTag,
                            3,
                            XRegisterTag,
                            1
                        );
                        EmitBranchCall(action, location);
                        Write(set, true);
                    };
                }

                if (body is Expr.Case
                    {
                        Value: Expr.Call transform, Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom sentinel }], Body: Expr.Variable kept },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable command], Body: Expr.Call invoke }]
                    }
                    && !sharesReturn && DistinctBindings(state, payload, command) && MatchesVariables(transform.Arguments, payload)
                    && MatchesVariables(invoke.Arguments, command, state) && kept.Name == state.Name
                    && TryResolveOrdinaryCallTarget(transform, out _) && TryResolveOrdinaryCallTarget(invoke, out _))
                {
                    var values = new HashSet<Atom>();
                    if (!CollectReturnedAtoms(transform, values) || values.Count < 2 || !values.Contains(sentinel))
                    {
                        return null;
                    }

                    sharesReturn = true;

                    return () =>
                    {
                        int resume = Label();
                        SaveState(4);
                        owner.MoveToX0(XRegisterTag, 3);
                        var at = EmitBranchCall(transform, location);
                        owner.EmitAtomTest(
                            0,
                            sentinel.Name,
                            resume,
                            AtomTypeBits
                        );
                        Mark(join);
                        Keep();
                        Mark(resume);
                        ReloadOutgoingY(0, 1);
                        EmitBranchTail(invoke, 1, at);
                    };
                }

                return null;
            }

            Action? ReadNested(
                Expr.Case decision,
                Atom tag,
                Erlang.Pattern.Variable state,
                Erlang.Pattern.Variable left,
                Erlang.Pattern.Variable right,
                Erlang.Pattern.Variable selector
            )
            {
                var plain = new Dictionary<Atom, Action>();
                var tags = new Dictionary<Atom, Action>();
                var alternatives = new Dictionary<Atom, Dictionary<Atom, Action>>();
                foreach (var arm in decision.Clauses)
                {
                    if (arm is not { Guard: null, Patterns: [var pattern], Body: Expr.Call call }
                        || !TryResolveOrdinaryCallTarget(call, out _))
                    {
                        return null;
                    }
                    switch (pattern)
                    {
                        case Erlang.Pattern.Literal { Value: Atom label }:
                            if (!MatchesVariables(call.Arguments, left, right) || !plain.TryAdd(label, () => Apply(call)))
                            {
                                return null;
                            }
                            break;
                        case Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom key },
                                Erlang.Pattern.Variable value]
                        }:
                            if (!DistinctBindings(
                                state,
                                left,
                                right,
                                selector,
                                value
                            )
                                || !MatchesVariables(
                                    call.Arguments,
                                    left,
                                    right,
                                    value
                                ) || alternatives.ContainsKey(key)
                                || !tags.TryAdd(key, () => Apply(call)))
                            {
                                return null;
                            }
                            break;
                        case Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom name },
                                Erlang.Pattern.Literal { Value: Atom detail }]
                        }:
                            if (!alternatives.TryGetValue(name, out var choices))
                            {
                                choices = [];
                                alternatives.Add(name, choices);
                                if (!tags.TryAdd(name, () => Dispatch(choices, 4, reject)))
                                {
                                    return null;
                                }
                            }
                            if (!MatchesVariables(call.Arguments, left, right) || !choices.TryAdd(detail, () => Apply(call)))
                            {
                                return null;
                            }
                            break;
                        default:
                            return null;
                    }
                }

                if (plain.Count < 2 || tags.Count < 2 || alternatives.Values.Any(rows => rows.Count < 2))
                {
                    return null;
                }

                return () =>
                {
                    int scalar = Label();
                    owner.EmitTuplePart(0, 0, 2);
                    owner.EmitAtomTest(2, tag.Name, failure);
                    owner.EmitTuplePart(0, 1, 2);
                    owner.EmitTupleCheck(2, 2, failure);
                    SaveState(3);
                    owner.EmitTuplePart(0, 2, 0);
                    owner.EmitTuplePart(2, 0, 1);
                    owner.EmitTuplePart(2, 1, 2);
                    owner.Op(IsTuple, LabelTag, scalar);
                    owner.Operand(XRegisterTag, 0);
                    owner.Op(TestArity, LabelTag, reject);
                    owner.Operand(XRegisterTag, 0);
                    owner.Operand(BeamWire.UnsignedTag, 2);
                    owner.EmitTuplePart(0, 0, 3);
                    owner.EmitTuplePart(0, 1, 4);
                    Dispatch(tags, 3, reject);
                    Mark(scalar);
                    Dispatch(plain, 0, reject);
                };

                void Apply(Expr.Call call)
                {
                    owner.MoveToX0(XRegisterTag, 1);
                    owner.MoveRegister(
                        XRegisterTag,
                        2,
                        XRegisterTag,
                        1
                    );
                    if (call.Arguments.Count == 3)
                    {
                        owner.MoveRegister(
                            XRegisterTag,
                            4,
                            XRegisterTag,
                            2
                        );
                    }
                    EmitBranchCall(call, location);
                    owner.Op(Jump, LabelTag, join);
                }
            }

            Action? ReadEffect(Erlang.Pattern.Variable state, Expr body)
            {
                if (body is Expr.Variable copy && copy.Name == state.Name)
                {
                    return () =>
                    {
                        owner.MoveToX0(XRegisterTag, 1);
                        owner.instructions.WriteByte(Return);
                    };
                }
                if (body is Expr.Call { Arguments.Count: 0 } tail && TryResolveOrdinaryCallTarget(tail, out _))
                {
                    return () => EmitPreparedTail(tail, location);
                }
                if (body is not Expr.Sequence sequence)
                {
                    return null;
                }
                if (sequence.Items is [
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable value, Value: Expr.Call
                        {
                            Arguments: [
                        Expr.Literal mode, Expr.RecordAccess input]
                        } action
                    }, Expr.RecordUpdate update]
                    && DistinctBindings(state, value) && Reads(input, state) && Writes(update, state, value)
                    && TryResolveOrdinaryCallTarget(action, out _))
                {
                    return () =>
                    {
                        SaveState(2);
                        owner.EmitTuplePart(1, input.Index, 1);
                        owner.EmitConstant(mode.Value, 0);
                        EmitBranchCall(action, location);
                        Write(update, true);
                    };
                }

                if (sequence.Items is [Expr.Call { Arguments: [Expr.RecordAccess member] } request, var last]
                    && Reads(member, state) && TryResolveOrdinaryCallTarget(request, out _))
                {
                    if (last is Expr.Call { Arguments.Count: 0 } finish && TryResolveOrdinaryCallTarget(finish, out _))
                    {
                        return () =>
                        {
                            EmitFrameAllocation(2, 0);
                            owner.EmitTuplePart(1, member.Index, 0);
                            EmitBranchTail(finish, 0, EmitBranchCall(request, location));
                        };
                    }

                    if (last is Expr.Variable same && same.Name == state.Name)
                    {
                        return () =>
                        {
                            SaveState(2);
                            owner.EmitTuplePart(1, member.Index, 0);
                            EmitBranchCall(request, location);
                            Keep();
                        };
                    }
                }
                if (sequence.Items.Count < 2 || sequence.Items[^1] is not Expr.Variable result || result.Name != state.Name)
                {
                    return null;
                }
                if (sequence.Items is [Expr.Call
                    {
                        Arguments: [
                        Expr.RecordAccess first, Expr.RecordAccess second, Expr.Literal option, Expr.RecordAccess third, var extra]
                    } send, _]
                    && Reads(first, state) && Reads(second, state) && Reads(third, state)
                    && TryResolveOrdinaryCallTarget(send, out _))
                {
                    if (extra is Expr.Call { Arguments: [Expr.RecordAccess child] } sub
                        && Reads(child, state) && TryResolveOrdinaryCallTarget(sub, out _))
                    {
                        return () =>
                        {
                            SaveState(2);
                            owner.EmitTuplePart(1, child.Index, 0);
                            var at = EmitBranchCall(sub, location);
                            owner.EmitTuplePart(
                                0,
                                first.Index,
                                1,
                                YRegisterTag
                            );
                            owner.EmitTuplePart(
                                0,
                                second.Index,
                                2,
                                YRegisterTag
                            );
                            owner.EmitTuplePart(
                                0,
                                third.Index,
                                3,
                                YRegisterTag
                            );
                            owner.MoveRegister(
                                XRegisterTag,
                                0,
                                XRegisterTag,
                                4
                            );
                            owner.MoveToX0(XRegisterTag, 1);
                            owner.MoveRegister(
                                XRegisterTag,
                                2,
                                XRegisterTag,
                                1
                            );
                            owner.EmitConstant(option.Value, 2);
                            EmitBranchCall(send, at);
                            Keep();
                        };
                    }
                    if (AttributeLiteral.TryNormalizeConstant(extra, out var literal))
                    {
                        return () =>
                        {
                            SaveState(2);
                            owner.EmitTuplePart(1, first.Index, 0);
                            owner.EmitTuplePart(1, second.Index, 1);
                            owner.EmitTuplePart(
                                0,
                                third.Index,
                                3,
                                YRegisterTag
                            );
                            owner.EmitConstant(literal, 4);
                            owner.EmitConstant(option.Value, 2);
                            EmitBranchCall(send, location);
                            Keep();
                        };
                    }
                }
                if (sequence.Items is [
                    Expr.Match { Pattern: Erlang.Pattern.Variable items, Value: Expr.Call { Arguments.Count: 0 } read },
                    Expr.Match { Pattern: Erlang.Pattern.Variable key, Value: Expr.RecordAccess field },
                    Expr.Call { Arguments: [Expr.Fun { SelfName: null } lambda, Expr.Variable list] } apply, _]
                    && DistinctBindings(state, items, key) && list.Name == items.Name && Reads(field, state)
                    && TryResolveOrdinaryCallTarget(read, out _) && TryResolveOrdinaryCallTarget(apply, out _))
                {
                    var available = new[] { state, items, key }.ToDictionary(v => v.Name, _ => (Term)Nil.Value, StringComparer.Ordinal);
                    try
                    {
                        var captures = ClosureCaptures.Capture(lambda, available);
                        if (captures.Count != 1 || !captures.ContainsKey(key.Name))
                        {
                            return null;
                        }
                    }
                    catch (NotSupportedException)
                    {
                        return null;
                    }

                    return () =>
                    {
                        SaveState(2);
                        var at = EmitBranchCall(read, location);
                        owner.EmitClosureAllocation(1, 1, 1);
                        owner.EmitTuplePart(
                            0,
                            field.Index,
                            1,
                            YRegisterTag
                        );
                        var old = variables;
                        variables = new Dictionary<string, int>(StringComparer.Ordinal);
                        int before = owner.closures.Count;
                        EmitGeneralClosure(
                            lambda,
                            heapChecked: true,
                            destination: 1,
                            captureRegisters: new Dictionary<string, int>(StringComparer.Ordinal) { [key.Name] = 1 }
                        );
                        if (owner.closures.Count == before + 1)
                        {
                            owner.closures[before] = owner.closures[before] with { ForwardDefinitionOrder = true };
                        }

                        variables = old;
                        owner.Op(Swap, XRegisterTag, 0);
                        owner.Operand(XRegisterTag, 1);
                        EmitBranchCall(apply, at);
                        Keep();
                    };
                }
                if (sequence.Items is [
                    Expr.Match { Pattern: Erlang.Pattern.Variable saved, Value: Expr.Call { Arguments: [Expr.RecordAccess target] } project },
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable composed, Value: Expr.Call
                        {
                            Arguments: [
                        Expr.List { Items: [Expr.Call { Arguments: [Expr.Literal parameter] } prefix, ..] } parts]
                        } combine
                    },
                    Expr.Call consume, _]
                    && DistinctBindings(state, saved, composed) && Reads(target, state)
                    && MatchesVariables(consume.Arguments, saved, composed)
                    && TryResolveOrdinaryCallTarget(project, out _) && TryResolveOrdinaryCallTarget(prefix, out _)
                    && TryResolveOrdinaryCallTarget(combine, out _) && TryResolveOrdinaryCallTarget(consume, out _)
                    && AttributeLiteral.TryNormalizeConstant(new Expr.List(parts.Items.Skip(1).ToArray(), parts.Tail), out var suffix))
                {
                    return () =>
                    {
                        EmitFrameAllocation(2, 2);
                        EmitFrameInitialization(0, 1);
                        SaveOutgoingX(1, 1);
                        owner.EmitTuplePart(1, target.Index, 0);
                        var at = EmitBranchCall(project, location);
                        SaveOutgoingX(0, 0);
                        owner.EmitConstant(parameter.Value, 0);
                        at = EmitBranchCall(prefix, at);
                        EmitOwnedRecordHeap(ConsHeapWords, 1);
                        owner.instructions.WriteByte(PutList);
                        owner.Operand(XRegisterTag, 0);
                        owner.LiteralOperand(suffix);
                        owner.Operand(XRegisterTag, 0);
                        at = EmitBranchCall(combine, at);
                        owner.MoveRegister(
                            XRegisterTag,
                            0,
                            XRegisterTag,
                            1
                        );
                        ReloadOutgoingY(0, 0);
                        EmitRangeTrim(1, 1);
                        EmitBranchCall(consume, at);
                        Keep();
                    };
                }

                return null;
            }
        }
    }
}
