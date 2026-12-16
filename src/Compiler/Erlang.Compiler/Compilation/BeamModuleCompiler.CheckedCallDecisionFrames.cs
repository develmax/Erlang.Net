using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record CheckedCallDecision(
            int Block,
            int? Selector,
            Term? Key,
            CheckedCallDecision? Match,
            CheckedCallDecision? Miss,
            CheckedCallLeaf? Leaf
        );

        private sealed record CheckedCallLeaf(
            string[] Parameters,
            VirtualTerminalCaseArm Arm,
            TerminalField[] Fields,
            DeferredEntryTupleFields? Deferred
        )
        {
            internal TerminalCaseBranch? Allocated { get; set; }

            internal Dictionary<int, (int Tag, int Register)>? Inputs { get; set; }
        }

        private bool TryEmitCheckedCallDecisionFrames(FunctionDefinition function)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled || recursiveClosure is not null
                || function.Clauses is not
                [
                {
                    Guard: null,
                    Body: Expr.Case
                    {
                        Value: Expr.Call producer,
                        Clauses:
                            [
                            { Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, ..] } tuple], Body: var matched },
                            { Guard: null, Patterns: [Erlang.Pattern.Any or Pattern.Variable { Name: VariableScopeNames.Wildcard }], Body: var unmatched }
                            ]
                    }
                } clause
                ]
                || !HasUnconditionalParameters(clause) || tuple.Items.Count >= FirstReservedXRegister)
            {
                return false;
            }

            string[] parameters = clause.Patterns.Cast<Pattern.Variable>().Select(pattern => pattern.Name).ToArray();
            if (ReadEntryCall(producer, parameters) is not { } start)
            {
                return false;
            }

            int carrier = parameters.Length;
            string[] projected = [.. parameters, VariableScopeNames.Wildcard, .. Enumerable.Repeat(VariableScopeNames.Wildcard, tuple.Items.Count - 1)];
            var fields = new List<TerminalField>();
            for (int field = 1; field < tuple.Items.Count; field++)
            {
                if (tuple.Items[field] is Pattern.Variable { Name: not VariableScopeNames.Wildcard } binding)
                {
                    int value = carrier + field;
                    projected[value] = binding.Name;
                    fields.Add(new(value, GetTupleElement, field));
                }
                else if (tuple.Items[field] is not (Erlang.Pattern.Any or Pattern.Variable { Name: VariableScopeNames.Wildcard }))
                {
                    return false;
                }
            }

            if (!HasDistinctTerminalBindings(projected))
            {
                return false;
            }

            var blocks = new List<BeamFrameBlock>();
            var leaves = new List<CheckedCallLeaf>();
            var shared = new HashSet<int>();
            int nextBlock = 1;
            if (ReadDecision(matched, projected, fields.ToArray()) is not { } yes
                || ReadDecision(unmatched, [.. parameters, VariableScopeNames.Wildcard], []) is not { } no
                || leaves.All(leaf => leaf.Deferred is null) && yes.Leaf is not null && no.Leaf is not null)
            {
                return false;
            }

            blocks.Add(new(
                0,
                [no.Block, yes.Block],
                [],
                RequiresFrame: true
            ));
            if (BeamFramePlacement.Place(0, blocks) is not { } placement
                || placement.Origins is not [0] || placement.Owners.Values.Any(origin => origin != 0))
            {
                return false;
            }

            var lifetimes = new List<BeamFrameValueLiveness.Interval>();
            int position = 2;
            int nextIdentity = projected.Length;
            var reservations = new List<Dictionary<int, int>>();
            foreach (CheckedCallLeaf leaf in leaves)
            {
                VirtualTerminalCaseArm arm = leaf.Deferred?.Arm ?? leaf.Arm;
                var lastUses = ReadTerminalLastUses(arm);
                int[] callPositions = TerminalCallPositions(arm);
                var stores = TerminalResultStorePositions(arm, callPositions);
                var deferred = leaf.Deferred is { } delayed
                    ? delayed.ByCall.Values.SelectMany(group => group).Concat(delayed.Returns).Select(field => field.Value).ToHashSet()
                    : [];
                var entry = Enumerable.Range(0, leaf.Parameters.Length).Where(id => !deferred.Contains(id));
                var local = BeamFrameValueLiveness.FindSavedValues(entry, arm.Operations);
                var identities = new Dictionary<int, int>();
                foreach (var (value, last) in lastUses)
                {
                    if (value <= carrier)
                    {
                        shared.Add(value);
                        identities.Add(value, value);
                        lifetimes.Add(new(value, position, position + last + 1));
                    }
                    else if (local.Contains(value))
                    {
                        int identity = nextIdentity++;
                        identities.Add(value, identity);
                        lifetimes.Add(new(identity, position + stores.GetValueOrDefault(value), position + last + 1));
                    }
                }

                reservations.Add(identities);
                position += arm.Operations.Length + 1;
            }

            lifetimes.AddRange(shared.Select(id => new BeamFrameValueLiveness.Interval(id, id == carrier ? 1 : 0, 2)));
            var (width, homes) = BeamFrameValueLiveness.AllocateBranchedYSlots(lifetimes);
            for (int index = 0; index < leaves.Count; index++)
            {
                CheckedCallLeaf leaf = leaves[index];
                var slots = reservations[index].ToDictionary(pair => pair.Key, pair => homes[pair.Value]);
                var initial = slots.Where(pair => pair.Key <= carrier)
                    .ToDictionary(pair => pair.Key, pair => (YRegisterTag, pair.Value));
                // X0 still holds the tuple. Keep the GC-visible X prefix initialized even when fields are skipped.
                int nextX = 1;
                foreach (TerminalField field in leaf.Deferred?.Entry ?? leaf.Fields)
                {
                    initial.Add(field.Value, slots.TryGetValue(field.Value, out int slot)
                        ? (YRegisterTag, slot)
                        : (XRegisterTag, nextX++));
                }

                leaf.Inputs = initial;
                leaf.Allocated = AllocateTerminalCaseRegisters(
                    leaf.Arm,
                    leaf.Parameters,
                    carrier,
                    deferredFields: leaf.Deferred,
                    inherited: new(width, initial, slots)
                );
                if (leaf.Allocated is null)
                {
                    return false;
                }
            }

            int live = Math.Max(EntryCallLiveCount(start, parameters), shared.Where(id => id != carrier).DefaultIfEmpty(-1).Max() + 1);
            EmitFrameAllocation(live, width);
            var inputs = shared.Where(id => id != carrier).ToDictionary(id => homes[id], id => id);
            int[] uninitialized = Enumerable.Range(0, width).Where(slot => !inputs.ContainsKey(slot)).ToArray();
            if (uninitialized.Length != 0)
            {
                owner.EmitSlotKills(uninitialized);
            }

            foreach (var (slot, input) in inputs.OrderBy(pair => pair.Key))
            {
                owner.MoveRegister(
                    XRegisterTag,
                    input,
                    YRegisterTag,
                    slot
                );
            }

            EmitEntryCall(start);
            if (homes.TryGetValue(carrier, out int savedCarrier))
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    savedCarrier
                );
            }

            BeamSourceLocation previous = CallLocation(start.Call, location);
            int missLabel = Label();
            owner.EmitRecordTest(
                missLabel,
                XRegisterTag,
                0,
                tag,
                tuple.Items.Count
            );
            EmitDecision(yes);
            Mark(missLabel);
            EmitDecision(no);

            return true;

            CheckedCallDecision? ReadDecision(Expr body, string[] scope, TerminalField[] projections)
            {
                int block = nextBlock++;
                if (body is Expr.Case
                    {
                        Value: Expr.Variable selected,
                        Clauses:
                        [
                        { Guard: null, Patterns: [Pattern.Literal { Value: Atom or Integer } key], Body: var onMatch },
                        { Guard: null, Patterns: [Erlang.Pattern.Any or Pattern.Variable { Name: VariableScopeNames.Wildcard }], Body: var onMiss }
                        ]
                    })
                {
                    int selector = Array.IndexOf(scope, selected.Name);
                    if (selector < 0 || selector == carrier
                        || ReadDecision(onMatch, scope, projections) is not { } accept
                        || ReadDecision(onMiss, scope, projections) is not { } reject)
                    {
                        return null;
                    }

                    if (selector < carrier)
                    {
                        shared.Add(selector);
                    }

                    blocks.Add(new(
                        block,
                        [reject.Block, accept.Block],
                        [],
                        RequiresFrame: false
                    ));

                    return new(
                        block,
                        selector,
                        key.Value,
                        accept,
                        reject,
                        null
                    );
                }

                if (LowerTerminalCaseArm(
                    null,
                    body,
                    scope,
                    lowerAppend: true
                ) is not { } arm)
                {
                    return null;
                }

                var used = ReadTerminalLastUses(arm);
                TerminalField[] read = projections.Where(field => used.ContainsKey(field.Value)).ToArray();
                var leaf = new CheckedCallLeaf(
                    scope,
                    arm,
                    read,
                    PlanDeferredEntryTupleFields(arm, carrier, read)
                );
                leaves.Add(leaf);
                blocks.Add(new(
                    block,
                    [],
                    [],
                    arm.RequiresFrame
                ));

                return new(
                    block,
                    null,
                    null,
                    null,
                    null,
                    leaf
                );
            }

            void EmitDecision(CheckedCallDecision decision)
            {
                if (decision.Leaf is { } leaf)
                {
                    foreach (TerminalField field in leaf.Deferred?.Entry ?? leaf.Fields)
                    {
                        var (regTag, reg) = leaf.Inputs![field.Value];
                        owner.Op(GetTupleElement, XRegisterTag, 0);
                        owner.Operand(BeamWire.UnsignedTag, field.Index);
                        owner.Operand(regTag, reg);
                    }

                    EmitTerminalCaseArm(
                        leaf.Allocated!,
                        frame: true,
                        frameAlreadyOpen: true,
                        startLine: previous
                    );

                    return;
                }

                int selected = decision.Selector!.Value;
                int alternative = Label();
                if (selected > carrier)
                {
                    owner.EmitTuplePart(0, selected - carrier, 1);
                    owner.Op(ExactEqualTest, LabelTag, alternative);
                    owner.Operand(XRegisterTag, 1);
                }
                else
                {
                    owner.Op(ExactEqualTest, LabelTag, alternative);
                    owner.Operand(YRegisterTag, homes[selected]);
                }

                owner.LiteralOperand(decision.Key!);
                EmitDecision(decision.Match!);
                Mark(alternative);
                EmitDecision(decision.Miss!);
            }
        }
    }
}
