using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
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
                || firstDefault.Name == secondDefault.Name && firstDefault.Name != VariableScopeNames.Wildcard
                || fallback.Body is not Expr.Literal { Value: Atom defaultAtom })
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
            var defaultResult = new AtomMatrixResult(defaultAtom, -1);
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
                    else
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
