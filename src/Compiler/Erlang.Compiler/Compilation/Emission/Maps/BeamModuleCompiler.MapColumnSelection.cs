using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private static (Atom[] Path, Erlang.Pattern Leaf)? ReadMapColumn(Erlang.Pattern pattern)
        {
            var path = new List<Atom>();
            while (pattern is MapPattern { Fields: [{ Key: Expr.Literal { Value: Atom key }, Value: var child }] })
            {
                path.Add(key);
                pattern = child;
            }

            return path.Count == 0 ? null : (path.ToArray(), pattern);
        }

        private void EmitMapColumn(
            int source,
            int target,
            IEnumerable<Atom> path,
            int failure
        )
        {
            foreach (var field in path)
            {
                EmitMapTest(source, failure);
                EmitKnownMapFields(
                    XRegisterTag,
                    source,
                    failure,
                    (field, XRegisterTag, target)
                );
                source = target;
            }
        }

        private Action? PlanDecoratedTail(
            Expr expression,
            Erlang.Pattern.Variable message,
            Erlang.Pattern.Variable context,
            bool saved
        )
        {
            if (expression is not Expr.Call
                {
                    Arguments: [Expr.Call { Arguments: [Expr.Variable input, Expr.Literal kind] } decorate,
                    Expr.Variable state]
                } tail || input.Name != message.Name || state.Name != context.Name
                || !DistinctBindings(message, context) || !TryResolveOrdinaryCallTarget(decorate, out _)
                || !TryResolveOrdinaryCallTarget(tail, out _))
            {
                return null;
            }

            return () =>
            {
                if (!saved)
                {
                    EmitFrameAllocation(2, 1);
                    SaveOutgoingX(1, 0);
                }
                owner.EmitConstant(kind.Value, 1);
                if (saved)
                {
                    ReloadOutgoingY(2, 0);
                    owner.MoveRegister(
                        YRegisterTag,
                        1,
                        YRegisterTag,
                        2
                    );
                    EmitRangeTrim(2, 1);
                }
                var at = EmitBranchCall(decorate, location);
                ReloadOutgoingY(0, 1);
                EmitBranchTail(tail, 1, at);
            };
        }

        private Action<int, Action>? PlanGuardedMapSelection(
            Expr body,
            Erlang.Pattern.Variable message,
            Erlang.Pattern.Variable context,
            Erlang.Pattern.Variable payload
        )
        {
            if (body is not Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.Literal name] } test, Clauses: [
                    { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom missing }], Body: Expr.Literal done },
                    {
                        Guard: null, Patterns: [var other], Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable bound, Value: Expr.Case
                                {
                                    Value: Expr.Call lookup, Clauses: [
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                                        {
                                            Items: [Erlang.Pattern.Literal { Value: Atom tag },
                                Erlang.Pattern.Literal { Value: Atom desired }]
                                        }], Body: Expr.Literal special
                                    },
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal tagAgain, var any] }],
                                        Body: Expr.Literal ordinary
                                    },
                                    { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom absent }], Body: Expr.Literal same }]
                                } decision
                            },
                        Expr.Case
                            {
                                Value: Expr.Variable selector, Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Literal condition], Body: Expr.Case
                                    {
                                        Value: Expr.Variable part, Clauses: [
                                        { Guard: null, Patterns: [var map], Body: Expr.Literal skip },
                                        { Guard: null, Patterns: [var anyPart], Body: var handle }]
                                    }
                                },
                                { Guard: null, Patterns: [var anySelection], Body: var forward }]
                            }]
                        }
                    }]
                }
                || !DistinctBindings(
                    message,
                    context,
                    payload,
                    bound
                ) || !IndependentVariables(
                    [other],
                    message,
                    context,
                    payload,
                    bound
                )
                || !IsWildcard(any) || !IsWildcard(anyPart) || !IsWildcard(anySelection)
                || !TryResolveOrdinaryCallTarget(test, out _) || !TryResolveOrdinaryCallTarget(lookup, out _)
                || lookup.Arguments.Any(field => field is not Expr.Literal) || !tag.Equals(tagAgain.Value)
                || !ordinary.Value.Equals(same.Value) || special.Value.Equals(ordinary.Value) || !special.Value.Equals(condition.Value)
                || selector.Name != bound.Name || part.Name != payload.Name || !done.Value.Equals(skip.Value)
                || ReadMapColumn(map) is not
                {
                    Leaf: Erlang.Pattern.Tuple
                    {
                        Items: [var ignored,
                    Erlang.Pattern.Literal { Value: Atom marker }]
                    }
                } column || !IsWildcard(ignored)
                || PlanDecoratedTail(
                    handle,
                    message,
                    context,
                    true
                ) is not { } filtered
                || PlanDecoratedTail(
                    forward,
                    message,
                    context,
                    true
                ) is not { } regular)
            {
                return null;
            }

            return (failure, remaining) =>
            {
                int finish = Label();
                int deliver = Label();
                int scalar = Label();
                int fallback = Label();
                EmitFrameAllocation(3, 3);
                SaveOutgoingX(2, 0);
                SaveOutgoingX(1, 1);
                SaveOutgoingX(0, 2);
                owner.EmitConstant(name.Value, 0);
                var at = EmitBranchCall(test, location);
                owner.Op(ExactNotEqualTest, LabelTag, finish);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(missing);
                for (int i = lookup.Arguments.Count - 1; i >= 0; --i)
                {
                    owner.EmitConstant(((Expr.Literal)lookup.Arguments[i]).Value, i);
                }
                EmitBranchCall(lookup, at);
                owner.Op(IsTuple, LabelTag, scalar);
                owner.Operand(XRegisterTag, 0);
                owner.Op(IsTaggedTuple, LabelTag, failure);
                owner.EmitTypedRegister(0, TupleTypeBits);
                owner.Operand(BeamWire.UnsignedTag, 2);
                owner.LiteralOperand(tag);
                owner.EmitTuplePart(0, 1, 0);
                owner.EmitAtomTest(0, desired.Name, fallback);
                owner.EmitTuplePart(
                    0,
                    1,
                    0,
                    YRegisterTag
                );
                EmitMapColumn(
                    0,
                    0,
                    column.Path,
                    deliver
                );
                owner.EmitTupleCheck(0, 2, deliver);
                owner.EmitTuplePart(0, 1, 0);
                owner.EmitAtomTest(0, marker.Name, deliver);
                Mark(finish);
                owner.EmitConstant(done.Value, 0);
                owner.EmitFrameReturn(3);
                Mark(deliver);
                filtered();
                Mark(scalar);
                owner.EmitAtomTest(0, absent.Name, failure);
                Mark(fallback);
                regular();
                remaining();
                Mark(Label());
                EmitCaseEnd(CaseSourceLocation(decision));
            };
        }

        private bool TryEmitMapColumnAlternatives(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [AliasPattern
                    {
                        Left: MapPattern { Fields.Count: 2 } combined,
                        Right: Erlang.Pattern.Variable source
                    }, Erlang.Pattern.Variable first], Body: var detailed
                },
                {
                    Guard: null, Patterns: [AliasPattern { Left: var path, Right: Erlang.Pattern.Variable message },
                        Erlang.Pattern.Variable second], Body: var accepted
                },
                { Guard: null, Patterns: [var shape, var ignored], Body: Expr.Literal discard },
                { Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable state], Body: var fallback }]
                || !IsWildcard(ignored) || ReadMapColumn(shape) is not { } column || !IsWildcard(column.Leaf)
                || ReadMapColumn(path) is not { Leaf: Erlang.Pattern.List { Items: [Erlang.Pattern.Literal prefix], Tail: null } } shortPath
                || !column.Path.SequenceEqual(shortPath.Path))
            {
                return false;
            }

            var fields = combined.Fields.OrderBy(field => field.Key is Expr.Literal literal
                && literal.Value.Equals(column.Path[0]) ? 0 : 1).ToArray();
            if (fields is not [{ Key: Expr.Literal root, Value: var nested },
                {
                    Key: Expr.Literal { Value: Atom extra },
                    Value: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable payload] }
                }]
                || !root.Value.Equals(column.Path[0]) || extra.Equals(root.Value)
                || ReadMapColumn(nested) is not { Leaf: Erlang.Pattern.List { Items: [Erlang.Pattern.Literal head, ..], Tail: null } list } deep
                || !deep.Path.SequenceEqual(column.Path.Skip(1)) || !head.Value.Equals(prefix.Value)
                || list.Items.Count < 2 || list.Items.Skip(1).Any(item => item is not Erlang.Pattern.Literal)
                || PlanGuardedMapSelection(
                    detailed,
                    source,
                    first,
                    payload
                ) is not { } select
                || PlanDecoratedTail(
                    accepted,
                    message,
                    second,
                    false
                ) is not { } shortTail
                || PlanDecoratedTail(
                    fallback,
                    input,
                    state,
                    false
                ) is not { } otherwise)
            {
                return false;
            }

            int single = owner.nextLabel + 4;
            int skip = single + 1;
            int missing = skip + 1;
            int failure = missing + 1;
            EmitMapColumn(
                0,
                2,
                column.Path,
                missing
            );
            owner.EmitNonemptyList(2, skip);
            owner.EmitListParts(
                2,
                XRegisterTag,
                3,
                XRegisterTag,
                2
            );
            owner.Op(ExactEqualTest, LabelTag, skip);
            owner.Operand(XRegisterTag, 3);
            owner.LiteralOperand(prefix.Value);
            owner.Op(ExactEqualTest, LabelTag, single);
            owner.Operand(XRegisterTag, 2);
            owner.LiteralOperand(Cons.From(list.Items.Skip(1).Cast<Erlang.Pattern.Literal>().Select(item => item.Value).ToArray()));
            EmitKnownMapFields(
                XRegisterTag,
                0,
                skip,
                (extra, XRegisterTag, 2)
            );
            owner.EmitRecordTest(
                skip,
                XRegisterTag,
                2,
                tag,
                2
            );
            select(
                failure,
                () =>
            {
                Mark(Label());
                owner.EmitNilTest(XRegisterTag, 2, skip);
                shortTail();
                Mark(Label());
                owner.EmitLiteralReturn(discard.Value);
                Mark(Label());
                otherwise();
            }
            );

            return true;
        }
    }
}
