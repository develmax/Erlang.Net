using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitRefinedListPair(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.Case
                    {
                        Value: var produce,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Literal marker, Erlang.Pattern.Tuple tuple], Tail: { } ignored }],
                            Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom result }, Expr.Variable field] }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.List
                            {
                                Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second], Tail: Erlang.Pattern.Variable rest
                            }],
                            Body: Expr.Case
                            {
                                Value: Expr.Call inspect,
                                Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom yes }],
                                    Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom pass }, Expr.Variable selected] }
                                },
                                {
                                    Patterns: [Erlang.Pattern.Literal { Value: Atom no }],
                                    Guard: Expr.Binary { Operator: ErlangOperators.ExactEqual, Left: Expr.Variable test, Right: Expr.Literal expected },
                                    Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom alternate }, Expr.Variable returned] }
                                },
                                { Guard: null, Patterns: [Erlang.Pattern.Literal fallback], Body: Expr.Literal other }
                                    ]
                            }
                        }
                        ]
                    } choice
                }
            ]
                || !DistinctBindings(
                    input,
                    first,
                    second,
                    rest
                ) || !IndependentVariables(tuple.Items.Append(ignored), input)
                || !IsEffectWildcard(ignored) || field.Name == input.Name || field.Name == VariableScopeNames.Wildcard
                || !MatchesVariables(inspect.Arguments, second) || !TryResolveOrdinaryCallTarget(inspect, out var module)
                || yes.Equals(no) || !fallback.Value.Equals(no) || test.Name != first.Name
                || selected.Name != second.Name || returned.Name != rest.Name
                || ReadProjectionChain(produce, input.Name) is not { } calls)
            {
                return false;
            }

            int position = Array.FindIndex(tuple.Items.ToArray(), p => p is Erlang.Pattern.Variable v && v.Name == field.Name);
            if (position < 0)
            {
                return false;
            }

            int ordinary = Label();
            int accepted = Label();
            int rejected = Label();
            int direct = Label();
            int invalid = Label();
            int malformed = Label();
            EmitGeneralFrame(1, 0, 3);
            var at = EmitProjectionChain(calls);
            owner.EmitNonemptyList(0, malformed);
            owner.EmitListParts(
                0,
                YRegisterTag,
                2,
                XRegisterTag,
                1
            );
            owner.Op(ExactEqualTest, LabelTag, ordinary);
            owner.Operand(YRegisterTag, 2);
            owner.LiteralOperand(marker.Value);
            owner.EmitNonemptyList(1, malformed);
            owner.Op(GetHead, XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            EmitTupleArityGuard(2, tuple.Items.Count, ordinary);
            EmitOwnedRecordHeap(3, 3);
            owner.EmitTuplePart(2, position, 0);
            EmitWrappingPair(result, 0);
            owner.EmitFrameReturn(3);

            Mark(ordinary);
            owner.EmitNonemptyList(1, malformed);
            owner.EmitListParts(
                1,
                YRegisterTag,
                1,
                YRegisterTag,
                0
            );
            ReloadOutgoingY(1, 0);
            EmitBranchCall(inspect with { Module = module }, at);
            EmitAtomMatrixSelection(0, invalid, new[] { (yes, accepted), (no, rejected) }.OrderBy(p => p.Item1, AtomDispatchOrder));
            Mark(accepted);
            EmitStackPair(pass, 1, 3);
            Mark(rejected);
            owner.Op(ExactEqualTest, LabelTag, direct);
            owner.Operand(YRegisterTag, 2);
            owner.LiteralOperand(expected.Value);
            EmitStackPair(alternate, 0, 3);
            Mark(direct);
            owner.EmitConstant(other.Value, 0);
            owner.EmitFrameReturn(3);

            Mark(invalid);
            EmitCaseEnd(null);
            Mark(malformed);
            EmitCaseEnd(CaseSourceLocation(choice));

            return true;
        }

        private sealed record PairSeriesItem(Atom Tag, Expr.Call Convert);
        private sealed record PairSeriesEnd(PairSeriesItem Head, Expr.Call Reverse, Expr.Call Last);
        private sealed record PairSeries(
            Atom Tag,
            int Width,
            int Key,
            int Payload,
            Expr.Call Classify,
            Atom Restart,
            DeferredCell[] Replacement,
            Expr.Call Reset,
            PairSeriesEnd Projected,
            PairSeriesEnd Original,
            PairSeriesItem Next,
            Expr.Call Continue
        );

        private PairSeriesItem? ReadSeriesItem(Expr value, Erlang.Pattern.Variable source, Erlang.Pattern.Variable accumulator)
        {
            if (value is not Expr.List
                {
                    Items: [Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Call convert] }],
                    Tail: Expr.Variable previous
                } || previous.Name != accumulator.Name || !MatchesVariables(convert.Arguments, source)
                || !TryResolveOrdinaryCallTarget(convert, out var module))
            {
                return null;
            }

            return new(tag, convert with { Module = module });
        }

        private PairSeriesEnd? ReadSeriesEnd(
            Expr expression,
            Erlang.Pattern.Variable input,
            Erlang.Pattern.Variable accumulator,
            Erlang.Pattern.Variable last
        )
        {
            if (expression is not Expr.Tuple
                {
                    Items: [
                Expr.Call { Module: ListModuleNames.Module, DynamicRemote: false, Function: ListModuleNames.Reverse, Arguments: [var head] } reverse,
                Expr.Call convert
            ]
                }
                || ReadSeriesItem(head, input, accumulator) is not { } item || !MatchesVariables(convert.Arguments, last)
                || !TryResolveOrdinaryCallTarget(convert, out var target))
            {
                return null;
            }

            return new(item, reverse, convert with { Module = target });
        }

        // A successful exit always reverses a nonempty cons in its first
        // component. Continuations are local tail calls back into this fold.
        private PairSeries? ReadPairSeries(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [var terminal], Tail: null }, Erlang.Pattern.Variable input],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable payload] } classify,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom success }, Erlang.Pattern.Variable projected] }],
                            Body: var finish
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom restart }, Erlang.Pattern.Variable next] }],
                            Body: Expr.Call { Arguments: [Expr.List { Items: [Expr.Tuple replacement], Tail: null }, Expr.Variable previous] } reset
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom empty }], Body: var original }
                        ]
                    }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [var element], Tail: Erlang.Pattern.Variable tail }, Erlang.Pattern.Variable accumulator],
                    Body: Expr.Call { Arguments: [Expr.Variable rest, var add] } step
                }
            ]
                || ReadEventRecord(terminal) is not { Alias: null } shape || ReadEventRecord(element) is not { Alias: null } other
                || !shape.Tag.Equals(other.Tag) || shape.Count != other.Count || !DistinctBindings(tail, accumulator)
                || !DistinctBindings(input, projected) || !DistinctBindings(input, next) || success.Equals(restart)
                || shape.Fields.ContainsKey(input.Name) || shape.Fields.ContainsKey(next.Name) || shape.Fields.ContainsKey(projected.Name)
                || other.Fields.ContainsKey(tail.Name) || other.Fields.ContainsKey(accumulator.Name)
                || !shape.Fields.TryGetValue(payload.Name, out int payloadIndex)
                || !HasOrdinaryClosedTryTarget(classify) || !HasOnlyProjectionOutcomes(classify, [empty], [success, restart])
                || !HasOrdinaryClosedTryTarget(reset) || reset.Function != function.Name || previous.Name != input.Name
                || !HasOrdinaryClosedTryTarget(step) || step.Function != function.Name || rest.Name != tail.Name
                || add is not Expr.List { Items: [Expr.Tuple { Items: [_, Expr.Call { Arguments: [Expr.Variable field] }] }] }
                || !other.Fields.TryGetValue(field.Name, out int index) || !shape.Fields.Values.Contains(index)
                || ReadSeriesItem(add, new(field.Name), accumulator) is not { } item)
            {
                return null;
            }

            var selected = new Erlang.Pattern.Variable(shape.Fields.Single(p => p.Value == index).Key);
            if (ReadSeriesEnd(
                finish,
                selected,
                input,
                projected
            ) is not { } fromPair
                || ReadSeriesEnd(
                    original,
                    selected,
                    input,
                    selected
                ) is not { } fromAtom)
            {
                return null;
            }

            var fields = new List<DeferredCell>();
            foreach (var part in replacement.Items)
            {
                if (part is Expr.Variable value && value.Name == selected.Name)
                {
                    fields.Add(new(YRegisterTag, 1));
                }
                else if (part is Expr.Variable use && use.Name == next.Name)
                {
                    fields.Add(new(YRegisterTag, 0));
                }
                else if (TryFoldSourceConstant(part, out var constant))
                {
                    fields.Add(new(0, 0, constant));
                }
                else
                {
                    return null;
                }
            }

            return new(
                shape.Tag,
                shape.Count,
                index,
                payloadIndex,
                classify,
                restart,
                fields.ToArray(),
                reset,
                fromPair,
                fromAtom,
                item,
                step
            );
        }

        private void EmitSeriesHead(
            PairSeriesItem item,
            int previous,
            int destination,
            BeamSourceLocation prior,
            out BeamSourceLocation at
        )
        {
            at = EmitBranchCall(item.Convert, prior);
            EmitOwnedRecordHeap(5, 1);
            EmitWrappingPair(item.Tag, 0);
            EmitFormatCons(
                XRegisterTag,
                0,
                YRegisterTag,
                previous,
                destination
            );
        }

        private void EmitSeriesEnd(PairSeriesEnd end, bool projected, BeamSourceLocation previous)
        {
            ReloadOutgoingY(1, 0);
            if (projected)
            {
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
                EmitRangeTrim(1, 2);
            }

            int prior = projected ? 1 : 2;
            EmitSeriesHead(
                end.Head,
                prior,
                0,
                previous,
                out var at
            );
            EmitFrameInitialization(prior, prior + 1);
            if (!projected)
            {
                EmitRangeTrim(1, 2);
            }

            at = EmitBranchCall(end.Reverse, at);
            SaveOutgoingX(0, 1);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 1);
            EmitBranchCall(end.Last, at);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(1);
        }

        private bool TryEmitPairSeries(FunctionDefinition function, int failure)
        {
            if (ReadPairSeries(function) is not { } plan)
            {
                return false;
            }

            int value = Label();
            int atom = Label();
            int advance = Label();
            owner.EmitNonemptyList(0, failure);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                3
            );
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                2,
                plan.Tag,
                plan.Width
            );
            owner.EmitTuplePart(2, plan.Key, 0);
            owner.EmitNilTest(XRegisterTag, 3, advance);
            EmitFrameAllocation(3, 3);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(0, 1);
            SaveOutgoingX(1, 2);
            owner.EmitTuplePart(2, plan.Payload, 0);
            var at = EmitBranchCall(plan.Classify, location);
            EmitAtomOrPairCheck(atom);
            owner.EmitTuplePart(0, 0, 1);
            EmitRangeProjection(0, 1, 0);
            owner.EmitAtomTest(1, plan.Restart.Name, value);
            EmitOwnedRecordHeap(3 + plan.Replacement.Length, 0);
            owner.EmitTupleHeader(XRegisterTag, plan.Replacement.Length);
            foreach (var item in plan.Replacement)
            {
                if (item.Literal is { } term)
                {
                    owner.LiteralOperand(term);
                }
                else
                {
                    owner.Operand(item.Tag, item.Position);
                }
            }
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            ReloadOutgoingY(2, 1);
            EmitPreparedFrameTail(new EntryCall(
                plan.Reset,
                null,
                [],
                []
            ), at, 3);

            Mark(value);
            EmitSeriesEnd(plan.Projected, true, at);
            Mark(atom);
            EmitSeriesEnd(plan.Original, false, at);
            Mark(advance);
            EmitFrameAllocation(4, 2);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(1, 1);
            EmitSeriesHead(
                plan.Next,
                1,
                1,
                location,
                out var last
            );
            ReloadOutgoingY(0, 0);
            EmitPreparedFrameTail(new EntryCall(
                plan.Continue,
                null,
                [],
                []
            ), last, 2);

            return true;
        }
    }
}
