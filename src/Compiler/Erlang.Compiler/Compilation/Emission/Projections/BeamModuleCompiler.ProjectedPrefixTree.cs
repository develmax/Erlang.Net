using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProjectedPrefixTree(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                { Guard: null, Patterns: [Erlang.Pattern.Variable original], Body: var body }
            ] || IsWildcard(original))
            {
                return false;
            }

            Expr.Match? match = null;
            Atom? tag = null;
            Expr.Case decision;
            FieldExclusions? extension = null;
            Integer? key = null;
            Expr.Call rejection;
            Term reason;
            if (body is Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Value: Expr.Variable tested, Pattern: Erlang.Pattern.Tuple
                        {
                            Items: [
                        Erlang.Pattern.Variable first, Erlang.Pattern.Variable line, Erlang.Pattern.Variable text
                    ]
                        }
                    } binding,
                    Expr.Case { Value: Expr.Variable value, Clauses.Count: >= 3 } choice
                ]
                } && tested.Name == original.Name && text.Name == value.Name
                && DistinctBindings(original, text) && IndependentVariables([first, line], original, text)
                && choice.Clauses[^1] is
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Literal { Value: Integer prefix }], Tail: var tail
                    }], Body: var expanded
                }
                && tail is not null && IsEffectWildcard(tail)
                && ReadFieldExclusions(original, expanded) is { } fields && fields.Left.Contains(prefix)
                && fields.Match.Pattern is Erlang.Pattern.Tuple names
                && names.Items.OfType<Erlang.Pattern.Variable>().All(item =>
                    item.Name != first.Name && item.Name != line.Name && item.Name != text.Name))
            {
                decision = choice;
                match = binding;
                key = prefix;
                extension = fields;
                reason = fields.Bad.Value;
                rejection = fields.Fallback;
            }
            else if (body is Expr.Case { Value: Expr.Variable selector, Clauses.Count: >= 3 } tagged
                && selector.Name == original.Name && tagged.Clauses[^1] is
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                        Erlang.Pattern.Literal { Value: Atom name }, Erlang.Pattern.Variable context, Erlang.Pattern.Variable input
                    ]
                    }], Body: Expr.Call
                    {
                        Arguments: [Expr.Variable source,
                        Expr.Tuple { Items: [Expr.Literal error, Expr.Variable payload] }]
                    } call
                } && DistinctBindings(original, context, input) && context.Name == source.Name
                && input.Name == payload.Name && HasOrdinaryClosedTryTarget(call))
            {
                decision = tagged;
                tag = name;
                rejection = call;
                reason = error.Value;
            }
            else
            {
                return false;
            }

            var rows = new Dictionary<Term, PrefixDispatch>();
            foreach (var clause in decision.Clauses.SkipLast(1))
            {
                if (clause is not { Guard: null, Patterns: [var pattern], Body: Expr.Literal result })
                {
                    return false;
                }

                if (tag is not null)
                {
                    if (pattern is not Erlang.Pattern.Tuple
                        {
                            Items: [
                        Erlang.Pattern.Literal marker, Erlang.Pattern.Variable ignored, var last
                    ]
                        } || !tag.Equals(marker.Value) || ignored.Name == original.Name)
                    {
                        return false;
                    }

                    pattern = last;
                }

                if (ReadClosedListPattern(pattern) is not Cons { Head: Integer initial } list
                    || initial.Equals(key) || !rows.TryAdd(list, new(0, _ => owner.EmitLiteralReturn(result.Value))
                    {
                        Result = result.Value
                    }))
                {
                    return false;
                }
            }

            int wrong = 0;
            int miss = 0;
            var children = new Dictionary<Integer, PrefixDispatch>();
            foreach (var group in rows.GroupBy(row => (Integer)((Cons)row.Key).Head))
            {
                var tails = group.ToDictionary(row => ((Cons)row.Key).Tail, row => row.Value);
                if (PlanPrefixDispatch(
                    tails,
                    tag is null ? 0 : 2,
                    () => miss,
                    false,
                    tag is null ? 2 : 3
                ) is not { } child)
                {
                    return false;
                }

                children.Add(group.Key, child);
            }

            if (extension is not null && key is not null)
            {
                children.Add(
                    key,
                    new(
                        1,
                        rest =>
                {
                    int invalid = Label();
                    owner.EmitNonemptyList(rest, invalid);
                    Pack(extension.Good.Value, 0);
                    owner.instructions.WriteByte(Return);
                    Mark(invalid);
                    Reject();
                }
                    )
                );
            }

            if (children.Count < 2)
            {
                return false;
            }

            wrong = Label();
            miss = Label();
            if (tag is null)
            {
                owner.EmitTupleCheck(0, 3, wrong);
            }
            else
            {
                EmitProjectionTest(IsTaggedTuple, 0, wrong);
                owner.Operand(BeamWire.UnsignedTag, 3);
                owner.LiteralOperand(tag);
            }

            owner.EmitTuplePart(0, 2, 1);
            owner.EmitNonemptyList(1, miss);
            owner.EmitListParts(
                1,
                XRegisterTag,
                2,
                XRegisterTag,
                3
            );
            int cursor = owner.nextLabel;
            List<(Integer Key, int Label)> labels = [];
            var ordered = children.OrderByDescending(pair => pair.Key.Value).ToArray();
            foreach (var (initial, child) in ordered)
            {
                labels.Add((initial, cursor));
                cursor += 1 + child.Labels;
            }

            EmitIntegerColumn(2, miss, labels);
            foreach (var child in ordered)
            {
                Mark(Label());
                child.Value.Emit(3);
            }

            if (match is null)
            {
                Mark(miss);
                Reject();
                EmitBinaryCaseFailure(decision, wrong, 0);
            }
            else
            {
                EmitBinaryCaseFailure(decision, miss, 1);
                EmitColumnMatchFailure(
                    wrong,
                    match,
                    XRegisterTag,
                    0
                );
            }

            return true;

            void Pack(Term atom, int destination)
            {
                EmitOwnedRecordHeap(3, 2);
                owner.EmitTupleHeader(XRegisterTag, 2, destination);
                owner.LiteralOperand(atom);
                owner.Operand(XRegisterTag, 1);
            }

            void Reject()
            {
                Pack(reason, 1);
                owner.EmitTuplePart(0, 1, 0);
                EmitPreparedTail(rejection, location);
            }
        }
    }
}
