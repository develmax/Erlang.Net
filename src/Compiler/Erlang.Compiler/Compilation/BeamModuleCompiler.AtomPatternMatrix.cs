using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitListResultMatrix(FunctionDefinition function)
        {
            if (function.Arity != 4 || function.Clauses.Count < 5
                || function.Clauses[^1] is not { Guard: null } fallback || !fallback.Patterns.All(IsWildcard)
                || !TryFoldSourceConstant(fallback.Body, out var empty) || empty is not Nil)
            {
                return false;
            }

            var failures = new List<(int Label, Expr.Match Match)>();
            var rows = new Dictionary<Atom, Dictionary<Atom, Action>>();
            foreach (var clause in function.Clauses.SkipLast(1))
            {
                if (clause is not
                    {
                        Guard: null, Patterns: [Pattern.Literal { Value: Atom key }, Pattern.Literal { Value: Atom column },
                    Pattern.Variable input, Pattern.Variable context]
                    }
                    || input.Name == VariableScopeNames.Wildcard || context.Name == input.Name
                    || ReadListResultArm(
                        function,
                        clause.Body,
                        input,
                        context,
                        failures
                    ) is not { } arm)
                {
                    return false;
                }

                if (!rows.TryGetValue(key, out var entriesForKey))
                {
                    rows.Add(key, entriesForKey = []);
                }

                if (!entriesForKey.TryAdd(column, arm))
                {
                    return false;
                }
            }

            if (rows.Count < 2 || rows.Values.Any(row => row.Count < 2))
            {
                return false;
            }

            int reject = Label();
            Dispatch(rows, 0, row => Dispatch(row, 1, action => action()));
            Mark(reject);
            owner.EmitLiteralReturn(empty);
            foreach (var (label, match) in failures)
            {
                EmitResultFailure(
                    label,
                    new BeamSourceLocation(location.File, match.SourceLine),
                    BadMatch,
                    0
                );
            }

            return true;

            void Dispatch<T>(Dictionary<Atom, T> choices, int register, Action<T> emit)
            {
                var order = choices.OrderBy(pair => pair.Key, Comparer<Atom>.Create(CompareAtoms))
                    .Select(pair => (pair.Key, Target: Label(), pair.Value)).ToArray();
                EmitAtomMatrixSelection(register, reject, order.Select(entry => (entry.Key, entry.Target)));
                foreach (var entry in order.Reverse())
                {
                    Mark(entry.Target);
                    emit(entry.Value);
                }
            }
        }

        private Action? ReadListResultArm(
            FunctionDefinition function,
            Expr body,
            Pattern.Variable input,
            Pattern.Variable context,
            List<(int Label, Expr.Match Match)> failures
        )
        {
            if (body is Expr.List { Tail: null, Items: [Expr.Tuple { Items: [Expr.Literal key, var expression] }] })
            {
                if (expression is Expr.Variable forwarded && forwarded.Name == input.Name)
                {
                    return () =>
                    {
                        EmitOwnedRecordHeap(5, 3);
                        EmitSingletonPair(key.Value, 2);
                        owner.instructions.WriteByte(Return);
                    };
                }

                if (expression is Expr.Call { Arguments: [Expr.Call { Arguments: [Expr.Variable value] } inner] } outer
                    && value.Name == input.Name && TryResolveOrdinaryCallTarget(inner, out _) && TryResolveOrdinaryCallTarget(outer, out _))
                {
                    return () =>
                    {
                        EmitFrameAllocation(3, 0);
                        owner.MoveRegister(
                            XRegisterTag,
                            2,
                            XRegisterTag,
                            0
                        );
                        var at = EmitBranchCall(inner, location);
                        EmitBranchCall(outer, at);
                        EmitOwnedRecordHeap(5, 1);
                        EmitSingletonPair(key.Value, 0);
                        owner.EmitFrameReturn();
                    };
                }

                return null;
            }

            if (body is not Expr.Sequence
                {
                    Items: [
                Expr.Match
                    {
                        Pattern: Pattern.Variable saved, Value: Expr.Call
                        {
                            Arguments: [
                    Expr.RecordAccess { Value: Expr.Variable source } access, Expr.Literal constant]
                        } lookup
                    },
                Expr.Match
                    {
                        Pattern: Pattern.Tuple { Items: [var left, Pattern.Variable result, var right] },
                        Value: Expr.Call { Arguments: [Expr.RecordAccess { Value: Expr.Variable same } repeated, Expr.Variable arg, Expr.Variable parameter] } query
                    } check,
                Expr.List
                    {
                        Tail: null, Items: [
                    Expr.Tuple { Items: [Expr.Literal first, Expr.Variable original] },
                    Expr.Tuple { Items: [Expr.Literal second, Expr.Variable projected] }]
                    }]
                }
                || !IsWildcard(left) || !IsWildcard(right) || !DistinctBindings(
                    input,
                    context,
                    saved,
                    result
                )
                || source.Name != context.Name || same.Name != context.Name || input.Name != arg.Name || original.Name != input.Name
                || parameter.Name != saved.Name || projected.Name != result.Name || repeated.Name != access.Name
                || repeated.Arity != access.Arity || !TryResolveOrdinaryCallTarget(lookup, out _) || !TryResolveOrdinaryCallTarget(query, out _)
                || !(HasProvenRecordInput(
                    function,
                    3,
                    access.Name,
                    access.Arity
                ) || ProvesCapturedRecord(function, access)))
            {
                return null;
            }

            return () =>
            {
                int bad = Label();
                failures.Add((bad, check));
                EmitFrameAllocation(4, 2);
                SaveOutgoingX(3, 0);
                SaveOutgoingX(2, 1);
                owner.EmitTuplePart(3, access.Index, 0);
                owner.EmitConstant(constant.Value, 1);
                var at = EmitBranchCall(lookup, location);
                owner.EmitTuplePart(
                    0,
                    repeated.Index,
                    1,
                    YRegisterTag
                );
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    2
                );
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    0
                );
                ReloadOutgoingY(1, 1);
                TrimConsumedInput(1);
                EmitBranchCall(query, at);
                EmitTupleShapeTest(
                    XRegisterTag,
                    0,
                    3,
                    bad
                );
                EmitOwnedRecordHeap(10, 1);
                owner.EmitTuplePart(0, 1, 0);
                EmitSingletonPair(second.Value, 0);
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.LiteralOperand(first.Value);
                owner.Operand(YRegisterTag, 0);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
                owner.EmitFrameReturn(1);
            };
        }

        private void EmitSingletonPair(Term key, int register)
        {
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(key);
            owner.Operand(XRegisterTag, register);
            EmitRecordCons(AtomTag, NilAtomIndex);
        }

        private bool ProvesCapturedRecord(FunctionDefinition target, Expr.RecordAccess access)
        {
            // A successful record read in a preceding append operand dominates
            // creation of a callback that closes over the unchanged argument.
            return !owner.IsDeclaredNative((target.Name, target.Arity)) && HasOnlyLocalCalls(
                target,
                4,
                (caller, call) =>
            {
                if (call.Arguments[3] is not Expr.Variable capture || caller.Clauses is not [
                    {
                        Guard: null, Body: Expr.Call
                        {
                            Arguments: [Expr.Fun
                            {
                                SelfName: null, Clauses: [
                                { Body: Expr.Call invocation } clause]
                            }, _]
                        }
                    } outer]
                    || !ReferenceEquals(invocation, call) || clause.Patterns.SelectMany(Semantics.Variables).Contains(capture.Name)
                    || !HasUnconditionalParameters(outer) || owner.IsDeclaredNative((caller.Name, caller.Arity)))
                {
                    return false;
                }

                int index = outer.Patterns.ToList().FindIndex(p => p is Pattern.Variable v && v.Name == capture.Name);

                return index >= 0 && HasOnlyLocalCalls(
                    caller,
                    caller.Arity,
                    (parent, invoke) =>
                    invoke.Arguments[index] is Expr.Variable argument && parent.Clauses.Any(row =>
                        row.Guard is null && HasUnconditionalParameters(row) && Dominates(row.Body, invoke, argument.Name))
                );
            }
            );

            bool Dominates(Expr source, Expr.Call invocation, string name)
            {
                while (source is Expr.Binary { Operator: ErlangOperators.Append } append)
                {
                    if (append.Left is Expr.Call earlier && earlier.Arguments.Any(argument =>
                        argument is Expr.RecordAccess { Value: Expr.Variable input } read && input.Name == name
                        && read.Name == access.Name && read.Arity == access.Arity))
                    {
                        return ReferenceEquals(append.Right, invocation)
                            || append.Right is Expr.Binary { Operator: ErlangOperators.Append } next && ReferenceEquals(next.Left, invocation);
                    }

                    source = append.Right;
                }

                return false;
            }
        }

        private bool TryEmitBranchLifetimes(FunctionDefinition function, int failure)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled || recursiveClosure is not null
                || owner.receiveScratchRegisters is not null || function.Clauses.Any(c => c.Guard is not null))
            {
                return false;
            }

            return TryEmitPairConstantMatrix(function, failure)
                || TryEmitClosedFlagMatrix(function)
                || function.Clauses is [var clause] && (TryEmitAppendReductions(clause, failure)
                    || TryEmitMembershipPredicate(clause) || TryEmitValidatedProjection(clause)
                    || TryEmitRecoveredRequest(clause) || TryEmitAlternateListInput(clause));
        }

        private bool TryEmitPairConstantMatrix(FunctionDefinition function, int failure)
        {
            if (function.Clauses.Count < 3)
            {
                return false;
            }

            var rows = new Dictionary<Atom, List<(Atom? Key, Term Value)>>();
            foreach (var clause in function.Clauses)
            {
                if (clause.Patterns is not [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom first }, var second] }]
                    || second is not (Pattern.Literal { Value: Atom } or Erlang.Pattern.Any or Erlang.Pattern.Variable)
                    || !TryFoldSourceConstant(clause.Body, out var value))
                {
                    return false;
                }

                if (!rows.TryGetValue(first, out var group))
                {
                    rows[first] = group = [];
                }

                group.Add(((second as Pattern.Literal)?.Value as Atom, value));
            }

            if (rows.Count < 2 || rows.Values.Any(group => group[^1].Key is not null
                || group.Take(group.Count - 1).Any(row => row.Key is null)))
            {
                return false;
            }

            var arms = rows.OrderBy(pair => pair.Key, Comparer<Atom>.Create(CompareAtoms))
                .Select(pair => (pair.Key, Target: Label(), pair.Value)).ToArray();
            EmitTupleShapeTest(
                XRegisterTag,
                0,
                2,
                failure
            );
            owner.EmitTuplePart(0, 0, 1);
            EmitAtomMatrixSelection(1, failure, arms.Select(arm => (arm.Key, arm.Target)));
            foreach (var arm in arms.Reverse())
            {
                Mark(arm.Target);
                if (arm.Value.Count > 1)
                {
                    owner.EmitTuplePart(0, 1, 0);
                }

                foreach (var (key, value) in arm.Value)
                {
                    if (key is null)
                    {
                        owner.EmitLiteralReturn(value);
                        continue;
                    }

                    int next = Label();
                    owner.EmitAtomTest(0, key.Name, next);
                    owner.EmitLiteralReturn(value);
                    Mark(next);
                }
            }

            return true;
        }

        private bool TryEmitClosedFlagMatrix(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable or Erlang.Pattern.Any, Pattern.Literal
                    { Value: Atom { Name: ErlangBooleanAtoms.False } }], Body: var fallback
                }, _, _, ..]
                || !TryFoldSourceConstant(fallback, out var defaultValue))
            {
                return false;
            }

            var rows = new Dictionary<Atom, Action>();
            foreach (var clause in function.Clauses.Skip(1))
            {
                if (clause.Patterns is not [Pattern.Literal { Value: Atom key }, Pattern.Literal
                    { Value: Atom { Name: ErlangBooleanAtoms.True } }] || rows.ContainsKey(key))
                {
                    return false;
                }

                if (TryFoldSourceConstant(clause.Body, out var literal))
                {
                    rows.Add(key, () => owner.EmitLiteralReturn(literal));
                }
                else if (ReadPairedConstruction(clause.Body) is { } construct)
                {
                    rows.Add(key, construct);
                }
                else
                {
                    return false;
                }
            }

            var signature = (function.Name, function.Arity);
            var facts = owner.ReadResultAlternatives();
            if (facts?.ReadOnlyAtoms(signature, 0) is not { } domain || !domain.SetEquals(rows.Keys)
                || facts.ReadOnlyAtoms(signature, 1) is not { Count: 2 } flags
                || flags.Any(a => a.Name is not (ErlangBooleanAtoms.True or ErlangBooleanAtoms.False)))
            {
                return false;
            }

            var arms = rows.OrderBy(pair => pair.Key, Comparer<Atom>.Create(CompareAtoms))
                .Select(pair => (pair.Key, Target: Label(), pair.Value)).ToArray();
            int disabled = Label();
            owner.EmitAtomTest(1, ErlangBooleanAtoms.True, disabled);
            EmitAtomMatrixSelection(
                0,
                arms[0].Target,
                arms.Skip(1).Select(arm => (arm.Key, arm.Target)),
                AtomTypeBits
            );
            foreach (var arm in arms.Reverse())
            {
                Mark(arm.Target);
                arm.Value();
            }

            Mark(disabled);
            owner.EmitLiteralReturn(defaultValue);

            return true;
        }

        private static bool ReadTagChoice(
            Expr source,
            out Atom tag,
            out Term yes,
            out Term no
        )
        {
            tag = null!;
            yes = no = null!;
            if (source is not Expr.Case
                {
                    Clauses: [
                    { Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom key }, Erlang.Pattern.Any or Erlang.Pattern.Variable { Name: VariableScopeNames.Wildcard }] }], Body: var first },
                    { Guard: null, Patterns: [Erlang.Pattern.Any or Erlang.Pattern.Variable { Name: VariableScopeNames.Wildcard }], Body: var second }]
                }
                || !TryFoldSourceConstant(first, out yes) || !TryFoldSourceConstant(second, out no))
            {
                return false;
            }

            tag = key;

            return true;
        }

        private void EmitTagChoice(
            Atom key,
            Term yes,
            Term no,
            int destination,
            int registerTag
        )
        {
            int other = Label();
            int join = Label();
            owner.EmitRecordTest(
                other,
                XRegisterTag,
                0,
                key,
                2
            );
            owner.EmitConstant(yes, destination, registerTag);
            JumpTo(join);
            Mark(other);
            owner.EmitConstant(no, destination, registerTag);
            Mark(join);
        }

        private Action? ReadPairedConstruction(Expr source)
        {
            if (source is not Expr.Sequence
                {
                    Items: [
                Expr.Match { Pattern: Pattern.Variable result, Value: Expr.Call { Arguments: [] } call },
                Expr.Match { Pattern: Pattern.Variable choice, Value: Expr.Case { Value: Expr.Variable input } decision },
                var body]
                } || input.Name != result.Name || !DistinctBindings(result, choice)
                || !TryResolveOrdinaryCallTarget(call, out _) || !ReadTagChoice(
                    decision,
                    out var key,
                    out var yes,
                    out var no
                ))
            {
                return null;
            }

            // Construct inside out. Each input dies once, allowing the parent to
            // reuse the lowest register of its children after reading them.
            var free = new Dictionary<string, int> { [result.Name] = 0, [choice.Name] = 1 };
            var steps = new List<Action>();
            int words = 0;
            var final = ReadValue(body);
            if (final is not { Register: 0 } || free.Count != 0 || words == 0)
            {
                return null;
            }

            return () =>
            {
                EmitFrameAllocation(0, 0);
                EmitBranchCall(call, location);
                EmitTagChoice(
                    key,
                    yes,
                    no,
                    1,
                    XRegisterTag
                );
                EmitOwnedRecordHeap(words, 2);
                foreach (var step in steps)
                {
                    step();
                }

                owner.EmitFrameReturn();
            };

            (int Register, Action Write)? ReadValue(Expr value)
            {
                if (TryFoldSourceConstant(value, out var constant))
                {
                    return (int.MaxValue, () => owner.LiteralOperand(constant));
                }

                if (value is Expr.Variable variable && free.Remove(variable.Name, out int register))
                {
                    return (register, () => owner.Operand(XRegisterTag, register));
                }

                bool singleton = value is Expr.List { Items.Count: 1, Tail: null };
                if (!singleton && value is not Expr.Tuple)
                {
                    return null;
                }

                var items = singleton ? ((Expr.List)value).Items : ((Expr.Tuple)value).Items;
                var writes = new List<Action>();
                int destination = int.MaxValue;
                foreach (var item in items)
                {
                    if (ReadValue(item) is not { } child)
                    {
                        return null;
                    }

                    destination = Math.Min(destination, child.Register);
                    writes.Add(child.Write);
                }

                if (destination == int.MaxValue)
                {
                    return null;
                }

                words += items.Count + 1;
                steps.Add(() =>
                {
                    if (singleton)
                    {
                        owner.instructions.WriteByte(PutList);
                        writes[0]();
                        owner.LiteralOperand(Nil.Value);
                        owner.Operand(XRegisterTag, destination);

                        return;
                    }

                    owner.EmitTupleHeader(XRegisterTag, items.Count, destination);
                    foreach (var write in writes)
                    {
                        write();
                    }
                });

                return (destination, () => owner.Operand(XRegisterTag, destination));
            }
        }

        private sealed record AtomMatrixResult(Atom? Constant, int Register);

        private sealed record AtomMatrixRow(Atom? Key, AtomMatrixResult Result);

        private bool TryEmitAtomPatternMatrix(FunctionDefinition function)
        {
            if (function.Arity != 2 || function.Clauses is not [_, _, .., { Guard: null } fallback]
                || fallback.Patterns is not [Pattern.Variable firstDefault, Pattern.Variable secondDefault]
                || firstDefault.Name == secondDefault.Name && firstDefault.Name != VariableScopeNames.Wildcard)
            {
                return false;
            }

            // The default arm can forward an untouched input. Both selector columns
            // are pure tests, so the value is still live on every rejection edge.
            AtomMatrixResult? defaultResult = fallback.Body switch
            {
                Expr.Literal { Value: Atom atom } => new(atom, -1),
                Expr.Variable read when read.Name == secondDefault.Name && !IsWildcard(secondDefault) => new(null, 1),
                Expr.Variable read when read.Name == firstDefault.Name && !IsWildcard(firstDefault) => new(null, 0),
                _ => null
            };
            if (defaultResult is null)
            {
                return false;
            }

            var groups = new Dictionary<Atom, List<AtomMatrixRow>>();
            foreach (Clause clause in function.Clauses.SkipLast(1))
            {
                if (clause is not { Guard: null, Patterns: [Pattern.Literal { Value: Atom key }, var value] })
                {
                    return false;
                }

                if (!groups.TryGetValue(key, out var rows))
                {
                    groups.Add(key, rows = []);
                }

                if (value is Pattern.Literal { Value: Atom secondKey }
                    && clause.Body is Expr.Literal { Value: Atom constant }
                    && rows.All(row => row.Key is not null && !row.Key.Equals(secondKey)))
                {
                    rows.Add(new AtomMatrixRow(secondKey, new AtomMatrixResult(constant, -1)));
                    continue;
                }

                if (rows.Count != 0 || value is not Pattern.Variable parameter
                    || parameter.Name == VariableScopeNames.Wildcard
                    || clause.Body is not Expr.Variable returned || returned.Name != parameter.Name)
                {
                    return false;
                }

                rows.Add(new AtomMatrixRow(null, new AtomMatrixResult(null, 1)));
            }

            if (groups.Count < 2 || groups.Values.All(rows => rows.Count == 1))
            {
                return false;
            }

            var atomOrder = Comparer<Atom>.Create((left, right) => TermOrder.Compare(left, right, exact: true));
            var arms = groups.OrderBy(entry => entry.Key, atomOrder).ToArray();
            foreach (var (_, rows) in arms)
            {
                if (rows.Count > 1)
                {
                    rows.Sort((left, right) => atomOrder.Compare(left.Key!, right.Key!));
                }
            }

            // beam_core_to_ssa groups the first pattern column before matching the
            // second. beam_ssa_share unifies identical returns; codegen visits the
            // default and ascending switch edges before reversing postorder.
            var defaultLabel = Label();
            var destinations = new Dictionary<AtomMatrixResult, int> { [defaultResult] = defaultLabel };
            var blocks = new List<(Atom? Key, List<AtomMatrixRow>? Rows, AtomMatrixResult? Result)>();
            var recorded = new HashSet<AtomMatrixResult> { defaultResult };
            blocks.Add((null, null, defaultResult));
            foreach (var (key, rows) in arms)
            {
                foreach (AtomMatrixRow row in rows)
                {
                    if (recorded.Add(row.Result))
                    {
                        destinations.Add(row.Result, Label());
                        blocks.Add((null, null, row.Result));
                    }
                }

                if (rows[0].Key is not null)
                {
                    blocks.Add((key, rows, null));
                }
            }

            var labels = arms.Where(group => group.Value[0].Key is not null).ToDictionary(group => group.Key, _ => Label());
            EmitAtomMatrixSelection(
                0,
                defaultLabel,
                arms.Select(group =>
                (group.Key, group.Value[0].Key is null ? destinations[group.Value[0].Result] : labels[group.Key]))
            );

            for (int index = blocks.Count - 1; index >= 0; index--)
            {
                var block = blocks[index];
                if (block.Result is { } result)
                {
                    Mark(destinations[result]);
                    if (result.Constant is { } value)
                    {
                        owner.EmitConstant(value, 0);
                    }
                    else if (result.Register != 0)
                    {
                        owner.MoveRegister(
                            XRegisterTag,
                            result.Register,
                            XRegisterTag,
                            0
                        );
                    }

                    owner.instructions.WriteByte(Return);
                    continue;
                }

                Mark(labels[block.Key!]);
                List<AtomMatrixRow> rows = block.Rows!;
                if (rows.Count > 1)
                {
                    EmitAtomMatrixSelection(1, defaultLabel, rows.Select(row => (row.Key!, destinations[row.Result])));
                    continue;
                }

                owner.Op(ExactEqualTest, LabelTag, defaultLabel);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(AtomTag, owner.Intern(rows[0].Key!.Name));
                owner.Op(Jump, LabelTag, destinations[rows[0].Result]);
            }

            return true;
        }

        private void EmitAtomMatrixSelection(
            int register,
            int failure,
            IEnumerable<(Atom Key, int Target)> arms,
            int type = 0
        )
        {
            var ordered = arms.ToArray();
            if (type == 0)
            {
                owner.Op(SelectValue, XRegisterTag, register);
            }
            else
            {
                owner.instructions.WriteByte(SelectValue);
                owner.EmitTypedRegister(register, type);
            }

            owner.Operand(LabelTag, failure);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, ordered.Length * 2);
            foreach (var (key, target) in ordered)
            {
                owner.Operand(AtomTag, owner.Intern(key.Name));
                owner.Operand(LabelTag, target);
            }
        }
    }
}
