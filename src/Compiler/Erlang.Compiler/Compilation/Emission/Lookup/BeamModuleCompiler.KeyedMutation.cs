using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record KeyedMutation(
            Atom Key,
            int Depth,
            int Selector,
            int Index,
            int Arity,
            Expr.Call Update,
            Term? Constant
        );

        private KeyedMutation? ReadKeyedMutation(Clause row, string record, int width)
        {
            if (row is not
                {
                    Guard: null, Patterns: [var command, AliasPattern alias],
                    Body: Expr.RecordUpdate
                    {
                        Value: Expr.Variable changed,
                        Fields: [{ Index: var index, Value: Expr.Call { Arguments: [Expr.Variable field, ..] args } update }]
                    } result
                }
                || !TryReadPatternAlias(alias, out var state, out var pattern)
                || pattern is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..] fields }
                || tag.Name != record || result.Name != record || result.Arity != width || fields.Count != width
                || index <= 0 || index >= width || fields[index] is not Erlang.Pattern.Variable input || input.Name != field.Name
                || !DistinctBindings(state, input) || state.Name != changed.Name || !TryResolveOrdinaryCallTarget(update, out _))
            {
                return null;
            }

            var unbound = new List<Erlang.Pattern> { state, input };
            var keys = fields.Select((p, i) => (Pattern: p, Index: i))
                .Where(entry => entry.Index != 0 && entry.Index != index && !IsWildcard(entry.Pattern)).ToArray();
            if (keys.Length == 0 && args.Count == 1)
            {
                if (command is Erlang.Pattern.Literal { Value: Atom plain })
                {
                    return new(
                        plain,
                        -1,
                        -1,
                        index,
                        width,
                        update,
                        null
                    );
                }
                if (command is Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom direct },
                        Erlang.Pattern.Variable ignored]
                    } && IndependentVariables([ignored], state, input))
                {
                    return new(
                        direct,
                        0,
                        -1,
                        index,
                        width,
                        update,
                        null
                    );
                }

                return null;
            }

            if (keys is not [{ Pattern: Erlang.Pattern.Variable key, Index: var selector }]
                || command is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom op }, AliasPattern argument] }
                || !TryReadPatternAlias(argument, out var payload, out var shape) || !DistinctBindings(
                    state,
                    input,
                    key,
                    payload
                )
                || args.Count is not (2 or 3) || args[^1] is not Expr.Variable last || last.Name != payload.Name)
            {
                return null;
            }

            Term? constant = null;
            if (args.Count == 3 && !AttributeLiteral.TryNormalizeConstant(args[1], out constant))
            {
                return null;
            }
            int depth = 0;
            unbound.Add(payload);
            while (shape is Erlang.Pattern.Tuple { Items: [var head, Erlang.Pattern.Variable remainder] })
            {
                depth++;
                unbound.Add(remainder);
                shape = head;
            }
            if (depth == 0 || shape is not Erlang.Pattern.Variable selected || selected.Name != key.Name
                || !IndependentVariables(unbound, key))
            {
                return null;
            }

            return new(
                op,
                depth,
                selector,
                index,
                width,
                update,
                constant
            );
        }

        private bool TryEmitKeyedMutation(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts()
                || function.Clauses is not [{ Body: Expr.RecordUpdate shape }, ..,
                { Guard: null, Patterns: [Erlang.Pattern.Variable ignored, Erlang.Pattern.Variable input], Body: Expr.Variable same }]
                || IsWildcard(input) || ignored.Name == input.Name || same.Name != input.Name)
            {
                return false;
            }

            var tagged = new SortedDictionary<Atom, KeyedMutation>(Comparer<Atom>.Create(CompareAtoms));
            KeyedMutation? scalar = null;
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (ReadKeyedMutation(row, shape.Name, shape.Arity) is not { } arm)
                {
                    return false;
                }
                if (arm.Depth < 0)
                {
                    if (scalar is not null)
                    {
                        return false;
                    }
                    scalar = arm;
                }
                else if (!tagged.TryAdd(arm.Key, arm))
                {
                    return false;
                }
            }
            if (scalar is null || tagged.Count < 2 || !HasProvenRecordInput(
                function,
                1,
                shape.Name,
                shape.Arity
            ))
            {
                return false;
            }

            var cases = tagged.Values.Reverse().Select(action => (Action: action, Target: Label())).ToArray();
            int other = Label();
            int keep = Label();
            owner.Op(IsTuple, LabelTag, other);
            owner.Operand(XRegisterTag, 0);
            owner.Op(TestArity, LabelTag, keep);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTuplePart(0, 0, 2);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitMembershipSelect(2, keep, cases.Reverse().Select(entry => ((Term)entry.Action.Key, entry.Target)));
            foreach (var (action, target) in cases)
            {
                Mark(target);
                Apply(action);
            }
            Mark(other);
            owner.EmitAtomTest(0, scalar.Key.Name, keep);
            Apply(scalar);
            Mark(keep);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);

            return true;

            void Apply(KeyedMutation arm)
            {
                if (arm.Depth > 0)
                {
                    int current = 0;
                    for (int i = 0; i < arm.Depth; i++)
                    {
                        owner.EmitTupleCheck(current, 2, keep);
                        if (i + 1 < arm.Depth)
                        {
                            owner.EmitTuplePart(current, 0, 2);
                            current = 2;
                        }
                    }
                    int first = current == 0 ? 2 : 3;
                    int second = current == 0 ? 3 : 2;
                    owner.EmitTuplePart(1, arm.Selector, first);
                    owner.EmitTuplePart(current, 0, second);
                    owner.Op(ExactEqualTest, LabelTag, keep);
                    owner.Operand(XRegisterTag, first);
                    owner.Operand(XRegisterTag, second);
                }

                EmitFrameAllocation(2, 1);
                SaveOutgoingX(1, 0);
                owner.EmitTuplePart(1, arm.Index, arm.Depth <= 0 ? 0 : 1);
                if (arm.Constant is not null)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        2
                    );
                    owner.MoveToX0(XRegisterTag, 1);
                    owner.EmitConstant(arm.Constant, 1);
                }
                else if (arm.Depth > 0)
                {
                    owner.Op(Swap, XRegisterTag, 0);
                    owner.Operand(XRegisterTag, 1);
                }
                EmitBranchCall(arm.Update, location);
                EmitOwnedRecordHeap(arm.Arity + 1, 1);
                EmitOwnedRecordUpdate(
                    arm.Arity,
                    YRegisterTag,
                    0,
                    0,
                    [(arm.Index, XRegisterTag, 0, null)]
                );
                owner.EmitFrameReturn(1);
            }
        }
    }
}
