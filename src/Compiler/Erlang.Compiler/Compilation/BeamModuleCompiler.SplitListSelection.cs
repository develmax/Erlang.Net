using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A variable row ends the preceding constructor run. Test its list before
        // expanding the atom guards. A failed projection must leave X0..X2 intact.
        private bool TryEmitSplitListSelection(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 3
                || function.Clauses.ToArray() is not [.. var rows, { Guard: null, Patterns: var args, Body: var fallback }]
                || !args.All(IsEffectWildcard) || !TryFoldSourceConstant(fallback, out var none))
            {
                return false;
            }
            var before = new List<(Atom Key, Action<int, int> Emit)>();
            var after = new List<(Atom Key, Action<int, int> Emit)>();
            var alternatives = new List<Atom>();
            var keys = new HashSet<Atom>();
            Action<int, int>? variable = null;
            var shared = new Dictionary<(Term, int), (int Uses, int Label)>();
            var rejected = new List<Action>();
            var alternativesFailed = 0;
            int final = 0;
            (Atom Key, Action<int, int> Emit, int Entry)[] suffix = [];
            foreach (var row in rows)
            {
                if (row.Patterns is not [var tag, Erlang.Pattern.List { Tail: null, Items.Count: > 0 } pattern, Erlang.Pattern.Variable context]
                    || !pattern.Items.All(item => item is Erlang.Pattern.Variable)
                    || pattern.Items.Count + 4 >= FirstReservedXRegister)
                {
                    return false;
                }
                var cells = pattern.Items.Cast<Erlang.Pattern.Variable>().ToArray();
                var names = new HashSet<string>(StringComparer.Ordinal);
                if (!cells.Append(context).All(v => IsWildcard(v) || names.Add(v.Name)))
                {
                    return false;
                }
                bool guarded = tag is Erlang.Pattern.Variable;
                if (tag is Erlang.Pattern.Variable input && row.Guard is Expr.GuardAlternatives guard
                    && variable is null && !IsWildcard(input) && names.Add(input.Name))
                {
                    foreach (var item in guard.Items)
                    {
                        if (item is not Expr.Binary
                            {
                                Operator: ErlangOperators.ExactEqual, Left: Expr.Variable tested,
                                Right: Expr.Literal { Value: Atom atom }
                            } || tested.Name != input.Name || !keys.Add(atom))
                        {
                            return false;
                        }
                        alternatives.Add(atom);
                    }
                }
                else if (tag is not Erlang.Pattern.Literal { Value: Atom key } || row.Guard is not null || !keys.Add(key))
                {
                    return false;
                }
                var used = LocalFunctionEntries.Walk(row.Body).OfType<Expr.Variable>().Select(v => v.Name).ToHashSet();
                if (guarded && used.Contains(((Erlang.Pattern.Variable)tag).Name))
                {
                    return false;
                }
                bool keep = variable is null;
                int rest = keep ? 3 : used.Count == 0 || used.Contains(context.Name) ? 0 : 1;
                var bindings = new Dictionary<string, int>();
                int fresh = keep ? 4 : rest == 0 ? 1 : 0;
                foreach (var cell in cells)
                {
                    if (!used.Contains(cell.Name))
                    {
                        continue;
                    }
                    if (IsWildcard(cell))
                    {
                        return false;
                    }
                    while (!keep && (fresh == rest || fresh == 2 && used.Contains(context.Name)))
                    {
                        fresh++;
                    }
                    bindings.Add(cell.Name, fresh++);
                }

                Action? body = null;
                if (TryFoldSourceConstant(row.Body, out var constant))
                {
                    Reserve(constant, 0);
                    body = () => ReturnValue(constant, 0, true);
                }
                else if (row.Body is Expr.Case { Value: Expr.Variable selector } choice && selector.Name == context.Name)
                {
                    var cases = new SortedDictionary<Atom, (Action? Code, Term? Value)>(Comparer<Atom>.Create(CompareAtoms));
                    Term? missing = null;
                    foreach (var arm in choice.Clauses)
                    {
                        if (arm.Guard != null || arm.Patterns is not [var pat] || missing != null)
                        {
                            return false;
                        }
                        if (IsEffectWildcard(pat) && TryFoldSourceConstant(arm.Body, out var miss))
                        {
                            missing = miss;
                            continue;
                        }
                        if (pat is not Erlang.Pattern.Literal { Value: Atom selected } || cases.ContainsKey(selected))
                        {
                            return false;
                        }
                        if (TryFoldSourceConstant(arm.Body, out var value))
                        {
                            Reserve(value, 0);
                            cases.Add(selected, (null, value));
                        }
                        else if (arm.Body is Expr.List { Tail: null, Items: [.., Expr.Call { Arguments: [Expr.Variable argument] } call] } literalList
                            && bindings.TryGetValue(argument.Name, out int register) && BindColumnCall(ref call)
                            && ReadConstantArguments(literalList.Items.SkipLast(1).ToArray()) is { } values)
                        {
                            cases.Add(
                                selected,
                                (() =>
                            {
                                EmitFrameAllocation(register + 1, 0);
                                if (register != 0)
                                {
                                    owner.MoveToX0(XRegisterTag, register);
                                }
                                EmitBranchCall(call, location);
                                EmitOwnedRecordHeap((values.Length + 1) * ConsHeapWords, 1);
                                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
                                foreach (var term in values.Reverse())
                                {
                                    EmitBranchCons(() => owner.LiteralOperand(term), 0, 0);
                                }
                                owner.EmitFrameReturn(0);
                            }, null)
                            );
                        }
                        else if (PlanNativeChoice(arm.Body, bindings) is { } run)
                        {
                            cases.Add(selected, (run, null));
                        }
                        else
                        {
                            return false;
                        }
                    }
                    if (cases.Count < 2 || IsWildcard(context))
                    {
                        return false;
                    }
                    body = () =>
                    {
                        bool duplicate = missing != null && missing.Equals(none);
                        int miss = duplicate ? final : Label();
                        var table = cases.Select(e => (e.Key, e.Value, Entry: e.Value.Value is { } term ? Target(term, 0) : Label())).ToArray();
                        owner.Op(SelectValue, XRegisterTag, 2);
                        owner.EmitMembershipSelectTable(miss, table.Select(e => ((Term)e.Key, e.Entry)).ToArray());
                        foreach (var branch in table.Reverse())
                        {
                            if (branch.Value.Value is { } item)
                            {
                                ReturnValue(item, 0, false);
                            }
                            else
                            {
                                Mark(branch.Entry);
                                branch.Value.Code!();
                            }
                        }
                        if (duplicate)
                        {
                            return;
                        }
                        if (missing != null)
                        {
                            Mark(miss);
                            owner.EmitConstant(missing, 0);
                            owner.instructions.WriteByte(Return);
                        }
                        else
                        {
                            rejected.Add(() => EmitBinaryCaseFailure(choice, miss, 2));
                        }
                    };
                }
                else if (!guarded && PlanNativeValidation(
                    row.Body,
                    bindings,
                    context,
                    Reserve,
                    Target,
                    ReturnValue
                ) is { } plan)
                {
                    body = plan;
                }
                else
                {
                    return false;
                }

                void Run(int early, int late)
                {
                    int current = 1;
                    for (int i = 0; i < cells.Length; i++)
                    {
                        owner.EmitNonemptyList(current, i == 0 ? early : late);
                        if (bindings.TryGetValue(cells[i].Name, out int reg))
                        {
                            owner.EmitListParts(
                                current,
                                XRegisterTag,
                                reg,
                                XRegisterTag,
                                rest
                            );
                        }
                        else
                        {
                            owner.Op(GetTail, XRegisterTag, current);
                            owner.Operand(XRegisterTag, rest);
                        }
                        current = rest;
                    }
                    EmitProjectionTest(IsNil, rest, late);
                    if (guarded)
                    {
                        int selected = Label();
                        Dispatch(after.Select(pair => pair.Key).Concat(alternatives), selected);
                        Mark(selected);
                    }
                    body!();
                }

                if (guarded)
                {
                    variable = Run;
                }
                else
                {
                    (keep ? before : after).Add(((Atom)((Erlang.Pattern.Literal)tag).Value, Run));
                }
            }
            if (variable == null || before.Count < 2 || after.Count < 2 || alternatives.Count < 2)
            {
                return false;
            }
            final = Label();
            alternativesFailed = Label();
            int retry = Label();
            suffix = after.OrderByDescending(p => p.Key, Comparer<Atom>.Create(CompareAtoms)).Select(p => (p.Key, p.Emit, Entry: Label())).ToArray();
            var prefix = before.OrderByDescending(p => p.Key, Comparer<Atom>.Create(CompareAtoms)).Select(p => (p.Key, p.Emit, Entry: Label())).ToArray();
            owner.Op(SelectValue, XRegisterTag, 0);
            owner.EmitMembershipSelectTable(retry, prefix.Reverse().Select(e => ((Term)e.Key, e.Entry)).ToArray());
            foreach (var arm in prefix)
            {
                Mark(arm.Entry);
                arm.Emit(alternativesFailed, retry);
            }
            Mark(retry);
            variable(alternativesFailed, alternativesFailed);
            Mark(alternativesFailed);
            Dispatch(after.Select(pair => pair.Key), 0);
            foreach (var arm in suffix)
            {
                Mark(arm.Entry);
                arm.Emit(final, final);
            }
            Mark(final);
            owner.EmitConstant(none, 0);
            owner.instructions.WriteByte(Return);
            foreach (var failure in rejected)
            {
                failure();
            }

            return true;

            void Dispatch(IEnumerable<Atom> labels, int other)
            {
                owner.Op(SelectValue, XRegisterTag, 0);
                owner.EmitMembershipSelectTable(
                    final,
                    labels.OrderBy(k => k, Comparer<Atom>.Create(CompareAtoms))
                    .Select(k => ((Term)k, suffix.FirstOrDefault(e => e.Key.Equals(k)).Entry is > 0 and var known ? known : other)).ToArray()
                );
            }

            void Reserve(Term value, int frame)
            {
                var key = (value, frame);
                shared[key] = (shared.GetValueOrDefault(key).Uses + 1, 0);
            }

            int Target(Term value, int frame)
            {
                var key = (value, frame);
                var item = shared[key];
                if (item.Label == 0)
                {
                    shared[key] = item = (item.Uses, Label());
                }

                return item.Label;
            }

            void ReturnValue(Term value, int frame, bool direct)
            {
                var key = (value, frame);
                var item = shared[key];
                shared[key] = (item.Uses - 1, item.Label);
                if (item.Uses > 1)
                {
                    if (direct)
                    {
                        JumpTo(Target(value, frame));
                    }

                    return;
                }
                if (item.Label != 0)
                {
                    Mark(item.Label);
                }
                if (frame < 0)
                {
                    EmitOwnedRecordHeap(3 * ConsHeapWords, 0);
                    owner.Op(PutList, YRegisterTag, 0);
                    owner.LiteralOperand(Term.List(Nil.Value));
                    owner.Operand(XRegisterTag, 0);
                    EmitBranchCons(() => owner.Operand(YRegisterTag, 1), 0, 0);
                    EmitBranchCons(() => owner.LiteralOperand(Nil.Value), 0, 0);
                    owner.EmitFrameReturn(4);

                    return;
                }
                owner.EmitConstant(value, 0);
                if (frame > 0)
                {
                    owner.EmitFrameReturn(frame);
                }
                else
                {
                    owner.instructions.WriteByte(Return);
                }
            }
        }

        private bool ReadNativeCondition(
            Expr? condition,
            string parameter,
            bool equal,
            out byte opcode
        )
        {
            opcode = 0;
            if (condition is not Expr.Binary { Operator: ErlangOperators.AndAlso, Left: Expr.Call test, Right: Expr.Binary relation }
                || test.Arguments is not [Expr.Variable source] || source.Name != parameter || !owner.ResolvesErlangBif(test)
                || relation.Left is not Expr.Call { Function: AutoImportNames.Node, Arguments: [Expr.Variable input] } remote
                || input.Name != source.Name || !owner.ResolvesErlangBif(remote)
                || relation.Right is not Expr.Call { Function: AutoImportNames.Node, Arguments: [] } local || !owner.ResolvesErlangBif(local)
                || relation.Operator != (equal ? ErlangOperators.ExactEqual : ErlangOperators.ExactNotEqual))
            {
                return false;
            }
            opcode = TypeGuardOpcode(test);

            return opcode is IsPid or IsPort;
        }

        private void EmitTypedNodeComparison(
            byte test,
            int source,
            int left,
            int right,
            int fail,
            bool equal = false
        )
        {
            EmitUnaryGuardInstruction(AutoImportNames.Node, 0);
            owner.EmitTypedRegister(source, test == IsPid ? PidTypeBits : PortTypeBits);
            owner.Operand(XRegisterTag, left);
            owner.Op(BifZero, BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Node, 0));
            owner.Operand(XRegisterTag, right);
            owner.Op(equal ? ExactEqualTest : ExactNotEqualTest, LabelTag, fail);
            owner.EmitTypedRegister(left, AtomTypeBits);
            owner.EmitTypedRegister(right, AtomTypeBits);
        }

        private Action? PlanNativeChoice(Expr body, Dictionary<string, int> bindings)
        {
            if (body is not Expr.If condition || condition.Clauses.ToArray() is not [.. var rows, { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: var fallback }]
                || !TryFoldSourceConstant(fallback, out var miss) || bindings.Count != 1 || bindings.Single().Value != 1)
            {
                return null;
            }
            var tests = new List<(byte Test, Term Result)>();
            foreach (var row in rows)
            {
                if (!ReadNativeCondition(
                    row.Guard,
                    bindings.Single().Key,
                    false,
                    out var test
                )
                    || !TryFoldSourceConstant(row.Body, out var value))
                {
                    return null;
                }
                tests.Add((test, value));
            }

            return () =>
            {
                for (int i = 0; i < tests.Count; i++)
                {
                    var check = tests[i];
                    int next = Label();
                    EmitProjectionTest(check.Test, 1, next);
                    EmitTypedNodeComparison(
                        check.Test,
                        1,
                        0,
                        i == tests.Count - 1 ? 1 : 2,
                        next
                    );
                    owner.EmitConstant(check.Result, 0);
                    owner.instructions.WriteByte(Return);
                    Mark(next);
                }
                owner.EmitConstant(miss, 0);
                owner.instructions.WriteByte(Return);
            };
        }

        private Action? PlanNativeValidation(
            Expr body,
            Dictionary<string, int> bindings,
            Erlang.Pattern.Variable context,
            Action<Term, int> reserve,
            Func<Term, int, int> target,
            Action<Term, int, bool> finish
        )
        {
            if (body is not Expr.Sequence sequence || sequence.Items.ToArray() is not [Expr.Match { Pattern: Erlang.Pattern.Variable first, Value: var start },
                Expr.Match { Pattern: Erlang.Pattern.Variable second, Value: var middle }, .. var tail]
                || !DistinctBindings(first, second) || bindings.ContainsKey(first.Name) || bindings.ContainsKey(second.Name)
                || first.Name == context.Name || second.Name == context.Name)
            {
                return null;
            }
            if (start is Expr.If)
            {
                return IsWildcard(context) && bindings.Count == 3 ? PlanNativeTriple(
                    start,
                    middle,
                    tail,
                    bindings,
                    first,
                    second
                ) : null;
            }
            if (bindings.Count != 3 || tail is not [var last] || start is not Expr.Case
                {
                    Value: Expr.Variable item, Clauses: [
                    {
                        Guard: var condition, Patterns: [var skip], Body: var denied
                    },
                    {
                        Guard: null, Patterns: [var any], Body: var accepted
                    }]
                }
                || !IsEffectWildcard(skip) || !IsEffectWildcard(any) || !IsNilExpression(accepted)
                || !ReadNativeCondition(
                    condition,
                    item.Name,
                    false,
                    out var test
                )
                || !TryFoldSourceConstant(denied, out var nonlocal) || nonlocal is not Atom
                || bindings.GetValueOrDefault(item.Name) != 4
                || middle is not Expr.Call { Arguments: [Expr.Variable data] } check || bindings.GetValueOrDefault(data.Name) != 5
                || !HasOrdinaryClosedTryTarget(check)
                || !HasFixedCallResult(check, e => IsNilExpression(e) || e is Expr.Literal { Value: Atom })
                || last is not Expr.Case
                {
                    Value: Expr.Variable cause, Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom primary }], Body: var failure
                    },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom secondary }], Body: Expr.List
                        {
                            Tail: null, Items: [
                        var empty, Expr.Variable a, Expr.Variable b, Expr.Call { Arguments: [Expr.Variable options] } read]
                        }
                    },
                    {
                        Guard: null, Patterns: [var other], Body: Expr.Case
                        {
                            Value: Expr.Tuple { Items: [Expr.Variable m, Expr.Variable n] }, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [var p, var q] }], Body: var both
                            },
                            {
                                Guard: null, Patterns: [var ignore], Body: Expr.List { Tail: null, Items: [var begin, Expr.Variable l, Expr.Variable r, var end] }
                            }]
                        }
                    }]
                }
                || cause.Name != context.Name || !IsEffectWildcard(other) || !IsEffectWildcard(ignore)
                || a.Name != first.Name || b.Name != second.Name || m.Name != second.Name || n.Name != first.Name || l.Name != first.Name || r.Name != second.Name
                || bindings.GetValueOrDefault(options.Name) != 6 || !BindColumnCall(ref read)
                || !IsEmptyListPattern(p) || !IsEmptyListPattern(q) || !IsNilExpression(empty) || !IsNilExpression(begin) || !IsNilExpression(end)
                || !TryFoldSourceConstant(failure, out var rejected) || !TryFoldSourceConstant(both, out var valid)
                || CompareAtoms(primary, secondary) <= 0)
            {
                return null;
            }
            var suffix = Term.List(Nil.Value);
            var common = Term.Tuple(suffix, Nil.Value);
            reserve(rejected, 4);
            reserve(common, -1);

            return () =>
            {
                int local = Label();
                int join = Label();
                int invoke = Label();
                int retry = Label();
                EmitFrameAllocation(7, 4);
                EmitFrameInitialization(0, 2);
                SaveOutgoingX(6, 2);
                SaveOutgoingX(2, 3);
                EmitProjectionTest(test, 4, local);
                EmitTypedNodeComparison(
                    test,
                    4,
                    0,
                    1,
                    local
                );
                owner.EmitConstant(nonlocal, 1, YRegisterTag);
                JumpTo(join);
                Mark(local);
                owner.EmitConstant(Nil.Value, 1, YRegisterTag);
                Mark(join);
                owner.MoveToX0(XRegisterTag, 5);
                var at = EmitBranchCall(check, location);
                SaveOutgoingX(0, 0);
                owner.Op(SelectValue, YRegisterTag, 3);
                owner.EmitMembershipSelectTable(retry, [(secondary, invoke), (primary, target(rejected, 4))]);
                finish(rejected, 4, false);
                Mark(invoke);
                ReloadOutgoingY(2, 0);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    3
                );
                owner.MoveRegister(
                    YRegisterTag,
                    1,
                    YRegisterTag,
                    2
                );
                EmitRangeTrim(2, 2);
                EmitBranchCall(read, at);
                EmitOwnedRecordHeap(8, 1);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 1), 0, 0);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
                EmitBranchCons(() => owner.LiteralOperand(Nil.Value), 0, 0);
                owner.EmitFrameReturn(2);
                Mark(retry);
                int bad = target(common, -1);
                int bits = AtomTypeBits | (ProperListTypeBits & ~ConsTypeBits);
                owner.Op(IsNil, LabelTag, bad);
                owner.EmitTypedRegister(0, bits);
                owner.Op(IsNil, LabelTag, bad);
                owner.EmitTypedRegister(1, bits, registerTag: YRegisterTag);
                owner.EmitConstant(valid, 0);
                owner.EmitFrameReturn(4);
                finish(common, -1, false);
            };
        }

        private Action? PlanNativeTriple(
            Expr start,
            Expr middle,
            Expr[] last,
            Dictionary<string, int> bindings,
            Erlang.Pattern.Variable first,
            Erlang.Pattern.Variable second
        )
        {
            if (start is not Expr.If
                {
                    Clauses: [
                    {
                        Guard: Expr.Call { Function: AutoImportNames.IsAtom, Arguments: [Expr.Variable input] } guard, Body: var ok
                    },
                    {
                        Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: var failed
                    }]
                }
                || !owner.ResolvesErlangBif(guard) || !bindings.TryGetValue(input.Name, out var index) || index != 0
                || !IsNilExpression(ok) || !TryFoldSourceConstant(failed, out var miss)
                || middle is not Expr.Case
                {
                    Value: Expr.Variable selector, Clauses: [
                    {
                        Guard: var a, Patterns: [var one], Body: var valueA
                    },
                    {
                        Guard: var b, Patterns: [var two], Body: var valueB
                    },
                    {
                        Guard: var test, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable field, var unused] }], Body: var valueC
                    },
                    {
                        Guard: null, Patterns: [var any], Body: var fallback
                    }]
                }
                || bindings.GetValueOrDefault(selector.Name) != 2
                || !IsEffectWildcard(one) || !IsEffectWildcard(two) || !IsEffectWildcard(any) || !IsEffectWildcard(unused)
                || !ReadNativeCondition(
                    a,
                    selector.Name,
                    true,
                    out byte typeA
                ) || !ReadNativeCondition(
                    b,
                    selector.Name,
                    true,
                    out byte typeB
                ) || typeA == typeB
                || !IsUnaryEntryTest(test, AutoImportNames.IsAtom, field) || IsWildcard(field) || bindings.ContainsKey(field.Name) || field.Name == first.Name || field.Name == second.Name
                || !IsNilExpression(valueA) || !IsNilExpression(valueB) || !IsNilExpression(valueC)
                || !TryFoldSourceConstant(fallback, out var invalid)
                || last is not [
                    Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable third, Value: Expr.Case
                    {
                        Value: Expr.Variable list, Clauses: [
                        {
                            Guard: null, Patterns: [var nil], Body: var empty
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.List { Items: [var ignored], Tail: { } rest }], Body: var nonempty
                        },
                        {
                            Guard: null, Patterns: [var all], Body: var wrong
                        }]
                    }
                },
                    Expr.List { Items: [Expr.Variable x, Expr.Variable y, Expr.Variable z], Tail: null }]
                || !DistinctBindings(first, second, third) || bindings.ContainsKey(third.Name)
                || x.Name != first.Name || y.Name != second.Name || z.Name != third.Name
                || bindings.GetValueOrDefault(list.Name) != 3 || !IsEmptyListPattern(nil) || !IsEffectWildcard(ignored) || !IsEffectWildcard(rest) || !IsEffectWildcard(all)
                || !TryFoldSourceConstant(empty, out var e) || !TryFoldSourceConstant(nonempty, out var ne) || !TryFoldSourceConstant(wrong, out var bad))
            {
                return null;
            }

            return () =>
            {
                int invalidName = Label();
                int next = Label();
                int alt = Label();
                int accepted = Label();
                int tuple = Label();
                int failure = Label();
                int tail = Label();
                int notCons = Label();
                int notNil = Label();
                EmitProjectionTest(IsAtom, 0, invalidName);
                owner.EmitConstant(Nil.Value, 0);
                JumpTo(next);
                Mark(invalidName);
                owner.EmitConstant(miss, 0);
                Mark(next);
                EmitProjectionTest(typeA, 2, alt);
                EmitTypedNodeComparison(
                    typeA,
                    2,
                    1,
                    4,
                    accepted
                );
                Mark(alt);
                EmitProjectionTest(typeB, 2, tuple);
                EmitTypedNodeComparison(
                    typeB,
                    2,
                    1,
                    4,
                    tuple,
                    true
                );
                Mark(accepted);
                owner.EmitConstant(Nil.Value, 1);
                JumpTo(tail);
                Mark(tuple);
                EmitTupleArityGuard(2, 2, failure);
                owner.EmitTuplePart(2, 0, 1);
                EmitProjectionTest(IsAtom, 1, failure);
                owner.EmitConstant(Nil.Value, 1);
                JumpTo(tail);
                Mark(failure);
                owner.EmitConstant(invalid, 1);
                Mark(tail);
                owner.EmitNonemptyList(3, notCons);
                Product(ne);
                Mark(notCons);
                EmitProjectionTest(IsNil, 3, notNil);
                Product(e);
                Mark(notNil);
                Product(bad);
            };

            void Product(Term lastValue)
            {
                EmitOwnedRecordHeap(4, 2);
                owner.Op(PutList, XRegisterTag, 1);
                owner.LiteralOperand(Term.List(lastValue));
                owner.Operand(XRegisterTag, 1);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 0);
                owner.instructions.WriteByte(Return);
            }
        }
    }
}
