using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private static Term? ReadClosedListTree(Pattern pattern)
        {
            if (pattern is not Erlang.Pattern.List list)
            {
                return ReadClosedTuplePatternLiteral(pattern);
            }

            if (!System.Runtime.CompilerServices.RuntimeHelpers.TryEnsureSufficientExecutionStack())
            {
                return null;
            }

            Term? tail = list.Tail is null ? Nil.Value : ReadClosedListTree(list.Tail);
            if (tail is null)
            {
                return null;
            }

            foreach (var item in list.Items.Reverse())
            {
                if (ReadClosedListTree(item) is not { } head)
                {
                    return null;
                }

                tail = new Cons(head, tail);
            }

            return tail;
        }

        private Action? ReadSelfResultTail(Expr body)
        {
            if (body is not Expr.Sequence
                {
                    Items: [Expr.Call first, Expr.Call
                    {
                        Arguments: [
                    Expr.Tuple { Items: [Expr.Literal tag, Expr.Call { Arguments.Count: 0, Function: AutoImportNames.Self, DynamicRemote: false } self] }]
                    } tail]
                }
                || !owner.ResolvesErlangBif(self) || ReadEntryCall(first, []) is not { } entry
                || !TryResolveOrdinaryCallTarget(tail, out var target))
            {
                return null;
            }

            return () =>
            {
                EmitFrameAllocation(0, 0);
                EmitEntryCall(entry);
                EmitOwnedRecordHeap(3, 0);
                EmitReceiverSelf(0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(tag.Value);
                owner.Operand(XRegisterTag, 0);
                EmitPreparedFrameTail(new EntryCall(
                    tail,
                    target,
                    [],
                    []
                ), CallLocation(first, location), 0);
            };
        }

        private Action? ReadAppendExpansion(
            Expr body,
            Dictionary<string, Term> constants,
            HashSet<string> scope,
            Dictionary<string, int> slots
        )
        {
            if (body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable extra, Value: Expr.Case
                        {
                            Value: Expr.Call select,
                            Clauses: [{ Guard: null, Patterns: [var test], Body: var fixedValue },
                            { Guard: null, Patterns: [var any], Body: Expr.Call load }]
                        }
                    }, ..,
                    Expr.Match { Pattern: Erlang.Pattern.Variable first, Value: Expr.Call left },
                    Expr.Match { Pattern: Erlang.Pattern.Variable second, Value: Expr.Call right }, var result]
                } sequence
                || ReadClosedTuplePatternLiteral(test) is not { } expected || !IsEffectWildcard(any)
                || ReadEntryCall(select, []) is not { } query || !TryFoldSourceConstant(fixedValue, out var literal)
                || ReadEntryCall(load, []) is not { } alternative || !BindOnce(
                    scope,
                    extra,
                    first,
                    second
                )
                || !AddLiteralBindings(sequence.Items.Skip(1).SkipLast(3), constants, scope)
                || ReadEntryCall(left, []) is not { } a || ReadEntryCall(right, []) is not { } b)
            {
                return null;
            }

            slots.Add(extra.Name, 1);
            slots.Add(first.Name, 0);
            if (ReadBoundAppend(
                result,
                constants,
                slots,
                second.Name
            ) is not { } plan)
            {
                return null;
            }

            return () =>
            {
                int choose = Label();
                int join = Label();
                EmitEntryCall(query);
                owner.Op(ExactEqualTest, LabelTag, choose);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(expected);
                owner.EmitConstant(literal, 1, YRegisterTag);
                owner.Op(Jump, LabelTag, join);
                Mark(choose);
                EmitEntryCall(alternative, CallLocation(select, location));
                SaveOutgoingX(0, 1);
                Mark(join);
                EmitEntryCall(a);
                SaveOutgoingX(0, 0);
                EmitEntryCall(b, CallLocation(left, location));
                EmitBoundAppend(plan, slots.Count, CallLocation(right, location));
            };
        }

        private Action? ReadPartitionedAppend(Expr expression)
        {
            var constants = new Dictionary<string, Term>(StringComparer.Ordinal);
            var scope = new HashSet<string>(StringComparer.Ordinal);
            if (expression is not Expr.Sequence
                {
                    Items: [..,
                Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable optional, Value: Expr.Case
                        {
                            Value: Expr.Call probe, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable item] }],
                                Body: Expr.List { Items: [Expr.Variable wrapped], Tail: null }
                            },
                            { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom absent }], Body: var fallback }]
                        } choice
                    },
                Expr.Case
                    {
                        Value: Expr.Call divide, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom pair },
                        Erlang.Pattern.List { Items: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable inner], Tail: null }], Tail: null }]
                            }],
                            Body: Expr.Sequence
                            {
                                Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable front, Value: var one },
                            Expr.Match { Pattern: Erlang.Pattern.Variable back, Value: var two }]
                            }
                        },
                        {
                            Guard: null, Patterns: [var other], Body: Expr.Sequence
                            {
                                Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable a, Value: var three },
                        Expr.Match { Pattern: Erlang.Pattern.Variable b, Value: var four }]
                            }
                        }]
                    },
                Expr.Case
                    {
                        Value: Expr.Call decide, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom key },
                        Erlang.Pattern.List { Items: [var header], Tail: { } rest }]
                            }], Body: var shorter
                        },
                        { Guard: null, Patterns: [var any], Body: var longer }]
                    }]
                } sequence
                || !AddLiteralBindings(sequence.Items.SkipLast(3), constants, scope)
                || !IsEffectWildcard(other) || !IsEffectWildcard(any) || !IsEffectWildcard(rest)
                || IsWildcard(item) || item.Name != wrapped.Name || scope.Contains(item.Name)
                || !BindOnce(scope, optional) || scope.Contains(inner.Name)
                || !IsWildcard(inner) && (inner.Name == front.Name || inner.Name == back.Name)
                || !BindOnce(scope, front, back) || a.Name != front.Name || b.Name != back.Name
                || ReadEntryCall(probe, []) is not { } load || !TryFoldSourceConstant(fallback, out var empty)
                || ReadEntryCall(divide, []) is not { } split || ReadEntryCall(decide, []) is not { } test
                || ReadSequenceConstant(one, constants) is not { } early || ReadSequenceConstant(two, constants) is not { } late
                || ReadSequenceConstant(three, constants) is not { } before || ReadSequenceConstant(four, constants) is not { } after
                || ReadClosedListTree(header) is not { } expected)
            {
                return null;
            }

            var slots = new Dictionary<string, int>(StringComparer.Ordinal) { [optional.Name] = 4, [front.Name] = 3, [back.Name] = 2 };
            if (ReadBoundAppend(shorter, constants, slots) is not { } small
                || ReadAppendExpansion(
                    longer,
                    constants,
                    scope,
                    slots
                ) is not { } expand)
            {
                return null;
            }

            return () =>
            {
                int absentLabel = Label();
                int partition = Label();
                int reverse = Label();
                int select = Label();
                int extended = Label();
                int error = Label();
                EmitFrameAllocation(0, slots.Count);
                EmitFrameInitialization(0, slots.Count);
                EmitEntryCall(load);
                EmitCheckedPairSelector(tag, absentLabel, error);
                EmitOwnedRecordHeap(ConsHeapWords, 1);
                owner.EmitTuplePart(0, 1, 0);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
                SaveOutgoingX(0, 4);
                owner.Op(Jump, LabelTag, partition);
                Mark(absentLabel);
                owner.EmitAtomTest(0, absent.Name, error);
                owner.EmitConstant(empty, 4, YRegisterTag);

                Mark(partition);
                EmitEntryCall(split);
                owner.EmitRecordTest(
                    reverse,
                    XRegisterTag,
                    0,
                    pair,
                    2
                );
                owner.EmitTuplePart(0, 1, 0);
                owner.EmitNonemptyList(0, reverse);
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    0
                );
                owner.EmitNonemptyList(1, reverse);
                owner.Op(GetTail, XRegisterTag, 1);
                owner.Operand(XRegisterTag, 1);
                owner.EmitNilTest(XRegisterTag, 1, reverse);
                owner.EmitNilTest(XRegisterTag, 0, reverse);
                owner.EmitConstant(late, 2, YRegisterTag);
                owner.EmitConstant(early, 3, YRegisterTag);
                owner.Op(Jump, LabelTag, select);
                Mark(reverse);
                owner.EmitConstant(after, 2, YRegisterTag);
                owner.EmitConstant(before, 3, YRegisterTag);

                Mark(select);
                EmitEntryCall(test);
                owner.EmitRecordTest(
                    extended,
                    XRegisterTag,
                    0,
                    key,
                    2
                );
                owner.EmitTuplePart(0, 1, 0);
                owner.EmitNonemptyList(0, extended);
                owner.Op(GetHead, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                owner.Op(ExactEqualTest, LabelTag, extended);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(expected);
                EmitBoundAppend(small, slots.Count, CallLocation(decide, location));
                Mark(extended);
                expand();
                EmitBooleanCaseFailure(error, CaseSourceLocation(choice));
            };
        }

        private bool TryEmitPartitionedAppendRows(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                { Guard: null, Patterns: [var empty], Body: var partitioned },
                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom first }], Body: var simple },
                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom second }], Body: var composite }]
                || !IsEmptyListPattern(empty) || first.Name == second.Name
                || ReadSelfResultTail(simple) is not { } plain || ReadBoundAppendSequence(composite) is not { } chain
                || ReadPartitionedAppend(partitioned) is not { } partition)
            {
                return false;
            }

            int failure = owner.nextLabel - 2;
            int list = Label();
            int fast = Label();
            int combine = Label();
            owner.Op(IsAtom, LabelTag, list);
            owner.Operand(XRegisterTag, 0);
            var actions = new[] { (first, fast), (second, combine) };
            EmitAtomMatrixSelection(
                0,
                failure,
                actions.OrderBy(p => p.Item1, AtomDispatchOrder),
                AtomTypeBits
            );
            foreach (var (_, target) in actions.OrderByDescending(p => p.Item1, AtomDispatchOrder))
            {
                Mark(target);
                if (target == fast)
                {
                    plain();
                }
                else
                {
                    chain();
                }
            }

            Mark(list);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            partition();

            return true;
        }
    }
}
