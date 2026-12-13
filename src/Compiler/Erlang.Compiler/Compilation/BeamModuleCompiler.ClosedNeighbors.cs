using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record NeighborProjection(
            Atom Tag,
            int Width,
            int Key,
            int Nested,
            int NestedWidth,
            int Inner,
            int Detail,
            int Extra
        );

        private static NeighborProjection? ReadNeighborProjection(Erlang.Pattern.Tuple head, Expr result, params Erlang.Pattern.Variable[] inputs)
        {
            if (head.Items is not [Erlang.Pattern.Literal { Value: Atom tag }, ..]
                || result is not Expr.Tuple
                {
                    Items: [Expr.Variable key,
                    Expr.Tuple { Items: [Expr.Variable inner, Expr.Variable detail] }, Expr.Variable extra]
                }
                || head.Items.OfType<Erlang.Pattern.Tuple>().ToArray() is not [var nested]
                || !IndependentVariables(
                    head.Items.Skip(1).SelectMany(item => item is Erlang.Pattern.Tuple tuple
                    ? tuple.Items.AsEnumerable() : Enumerable.Repeat(item, 1)),
                    inputs
                )
                || new[] { key.Name, inner.Name, detail.Name, extra.Name }.Distinct(StringComparer.Ordinal).Count() != 4)
            {
                return null;
            }

            int index = FindAtomParameter(head.Items, key.Name);
            int child = FindAtomParameter(nested.Items, inner.Name);
            int field = FindAtomParameter(head.Items, detail.Name);
            int payload = FindAtomParameter(head.Items, extra.Name);
            int at = head.Items.ToList().IndexOf(nested);
            if (index <= 0 || field <= 0 || payload <= 0 || at <= 0 || child < 0)
            {
                return null;
            }

            return new(
                tag,
                head.Items.Count,
                index,
                at,
                nested.Items.Count,
                child,
                field,
                payload
            );
        }

        private bool TryEmitOrderedNeighbors(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || function.Arity != 3 || !CanUseEntryTypeFacts()
                || function.Clauses is not [
                    var first, var second,
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.Variable target, Erlang.Pattern.Variable mode,
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Tuple exact], Tail: Erlang.Pattern.Variable remaining }],
                    Body: Expr.Case
                    {
                        Value: Expr.Variable rest, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.List
                            {
                                Items: [Erlang.Pattern.Tuple next],
                                Tail: Erlang.Pattern.Variable ignored
                            }], Body: var result
                        },
                        {
                            Guard: Expr.Binary
                            {
                                Operator: ErlangOperators.ExactEqual, Left: Expr.Variable a,
                                Right: Expr.Literal { Value: Atom left }
                            }, Patterns: [var empty], Body: Expr.Literal endA
                        },
                        {
                            Guard: Expr.Binary
                            {
                                Operator: ErlangOperators.ExactEqual, Left: Expr.Variable b,
                                Right: Expr.Literal { Value: Atom right }
                            }, Patterns: [var nil], Body: Expr.Literal endB
                        }]
                    } decision
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable saved, Erlang.Pattern.Variable carried,
                        Erlang.Pattern.List { Items: [var any], Tail: Erlang.Pattern.Variable more }], Body: Expr.Call again
                }]
                || !DistinctBindings(target, mode, remaining) || !DistinctBindings(saved, carried, more)
                || !IndependentVariables(
                    [any],
                    saved,
                    carried,
                    more
                ) || !MatchesVariables(
                    again.Arguments,
                    saved,
                    carried,
                    more
                )
                || !TryResolveOrdinaryCallTarget(again, out _) || remaining.Name != rest.Name
                || a.Name != mode.Name || b.Name != mode.Name || !IsEmptyListPattern(empty) || !IsEmptyListPattern(nil)
                || left.Name == right.Name || ReadNeighborProjection(
                    next,
                    result,
                    target,
                    mode,
                    remaining,
                    ignored
                ) is not { } plan
                || exact.Items.Count != plan.Width || exact.Items[0] is not Erlang.Pattern.Literal { Value: Atom marker }
                || marker.Name != plan.Tag.Name || exact.Items[plan.Key] is not Erlang.Pattern.Variable key || key.Name != target.Name
                || !IndependentVariables(
                    exact.Items.Where((_, i) => i != plan.Key && i > 0),
                    target,
                    mode,
                    remaining
                )
                || ReadSide(first) is not { } one || ReadSide(second) is not { } two
                || one.Tag.Name == two.Tag.Name || one.Plan != plan || two.Plan != plan
                || ReadForwardedAtomDomain(function, 1) is not { } domain || !domain.SetEquals([left, right])
                || !domain.SetEquals([one.Tag, two.Tag]))
            {
                return false;
            }

            int alternate = Label();
            int shared = Label();
            int retry = Label();
            int terminal = Label();
            int other = Label();
            int recurse = Label();
            int invalid = Label();
            owner.EmitAtomTest(1, one.Tag.Name, alternate);
            Compare(one.Reversed);
            JumpTo(shared);
            Mark(alternate);
            Compare(two.Reversed);
            Mark(shared);
            EmitOwnedRecordHeap(7, 6);
            owner.EmitTuplePart(4, plan.Inner, 0);
            owner.EmitTuplePart(3, plan.Detail, 1);
            owner.EmitTuplePart(3, plan.Extra, 2);
            Build(
                0,
                0,
                1,
                5,
                2
            );
            Mark(retry);
            owner.EmitListParts(
                2,
                XRegisterTag,
                3,
                XRegisterTag,
                2
            );
            owner.EmitRecordTest(
                recurse,
                XRegisterTag,
                3,
                plan.Tag,
                plan.Width
            );
            owner.EmitTuplePart(3, plan.Key, 3);
            owner.Op(ExactEqualTest, LabelTag, recurse);
            owner.Operand(XRegisterTag, 3);
            owner.Operand(XRegisterTag, 0);
            owner.EmitNonemptyList(2, terminal);
            Project(0, 1, invalid);
            EmitOwnedRecordHeap(7, 2);
            owner.EmitTuplePart(0, plan.Key, 2);
            owner.EmitTuplePart(0, plan.Detail, 3);
            owner.EmitTuplePart(0, plan.Extra, 0);
            owner.EmitTuplePart(1, plan.Inner, 1);
            Build(
                1,
                1,
                3,
                2,
                0
            );
            Mark(terminal);
            owner.EmitNilTest(XRegisterTag, 2, invalid);
            owner.EmitAtomTest(
                1,
                left.Name,
                other,
                AtomTypeBits
            );
            owner.EmitLiteralReturn(endA.Value);
            Mark(other);
            owner.EmitLiteralReturn(endB.Value);
            Mark(recurse);
            EmitPreparedTail(again, location);
            Mark(invalid);
            if (CaseSourceLocation(decision) is { } at)
            {
                owner.EmitLine(at);
            }
            owner.Op(CaseEnd, XRegisterTag, 2);

            return true;

            static (Atom Tag, NeighborProjection Plan, bool Reversed)? ReadSide(Clause row)
            {
                if (row is not
                    {
                        Patterns: [Erlang.Pattern.Variable position, Erlang.Pattern.Literal { Value: Atom label },
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Tuple tuple], Tail: Erlang.Pattern.Variable discarded }],
                        Guard: Expr.Binary
                        {
                            Operator: ErlangOperators.Less or ErlangOperators.Greater,
                            Left: Expr.Variable l, Right: Expr.Variable r
                        } test
                    }
                    || IsWildcard(position) || ReadNeighborProjection(
                        tuple,
                        row.Body,
                        position,
                        discarded
                    ) is not { } shape
                    || tuple.Items[shape.Key] is not Erlang.Pattern.Variable level
                    || !(l.Name == level.Name && r.Name == position.Name || r.Name == level.Name && l.Name == position.Name))
                {
                    return null;
                }

                return (label, shape, (test.Operator == ErlangOperators.Greater) != (r.Name == level.Name));
            }

            void Project(int current, int inner, int miss)
            {
                owner.Op(GetHead, XRegisterTag, 2);
                owner.Operand(XRegisterTag, current);
                owner.EmitRecordTest(
                    miss,
                    XRegisterTag,
                    current,
                    plan.Tag,
                    plan.Width
                );
                owner.EmitTuplePart(current, plan.Nested, inner);
                owner.EmitTupleCheck(inner, plan.NestedWidth, miss);
            }

            void Compare(bool reverse)
            {
                owner.EmitNonemptyList(2, failure);
                Project(3, 4, retry);
                owner.EmitTuplePart(3, plan.Key, 5);
                EmitOrderedPairLess(reverse ? 0 : 5, reverse ? 5 : 0, retry);
            }

            void Build(
                int pair,
                int nested,
                int detail,
                int key,
                int extra
            )
            {
                owner.EmitTupleHeader(XRegisterTag, 2, pair);
                owner.Operand(XRegisterTag, nested);
                owner.Operand(XRegisterTag, detail);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.Operand(XRegisterTag, key);
                owner.Operand(XRegisterTag, pair);
                owner.Operand(XRegisterTag, extra);
                owner.instructions.WriteByte(Return);
            }
        }
    }
}
