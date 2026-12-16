using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record TupleChoiceLeaf(
            Action<int, int, int> Emit,
            Term? Rejection = null,
            int Frame = 0,
            Expr.Case? Incomplete = null
        );

        // Disjoint first-column shapes may be sorted independently of source order.
        // Preserve the entire input in X0 until the final discriminator succeeds.
        private bool TryEmitCompoundTupleChoices(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Arity != 2
                || function.Clauses.Count < 4 || function.Clauses[^1] is not
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Variable input, _],
                    Body: var fallback
                } last || !HasUnconditionalParameters(last) || IsWildcard(input))
            {
                return false;
            }

            var wrappers = new List<Term>();
            while (fallback is Expr.Tuple { Items: [Expr.Literal tag, var nested] })
            {
                wrappers.Add(tag.Value);
                fallback = nested;
            }

            if (fallback is not Expr.Variable returned || returned.Name != input.Name)
            {
                return false;
            }

            var atoms = new SortedDictionary<Atom, EntryCall>(AtomDispatchOrder);
            var matrix = new SortedDictionary<int, SortedDictionary<Atom, List<(Atom? Key, TupleChoiceLeaf Plan)>>>();
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (row is
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom constant }, Erlang.Pattern.Variable state],
                        Body: Expr.Call direct
                    } && ReadEntryCall(direct, [string.Empty, state.Name]) is { } simple && atoms.TryAdd(constant, simple))
                {
                    continue;
                }

                if (row.Patterns is not [
                    Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom name }, _, ..] } tuple,
                    Erlang.Pattern.Variable context
                ] || tuple.Items.Count >= FirstReservedXRegister - 1)
                {
                    return false;
                }

                int width = tuple.Items.Count;
                var key = (tuple.Items[1] as Erlang.Pattern.Literal)?.Value as Atom;
                var fields = tuple.Items.Skip(key is null ? 1 : 2).ToArray();
                var variables = fields.OfType<Erlang.Pattern.Variable>().ToArray();
                if (variables.Length != fields.Length || !DistinctBindings([context, .. variables])
                    || ReadTupleChoiceLeaf(
                        row,
                        context,
                        variables,
                        key
                    ) is not { } leaf)
                {
                    return false;
                }

                if (!matrix.TryGetValue(width, out var columns))
                {
                    matrix.Add(width, columns = new(AtomDispatchOrder));
                }

                if (!columns.TryGetValue(name, out var matches))
                {
                    columns.Add(name, matches = []);
                }

                if (matches.Any(item => item.Key is null || key is null || item.Key.Equals(key)))
                {
                    return false;
                }

                matches.Add((key, leaf));
            }

            if (matrix.Count < 2 || matrix.Any(group => group.Key > 2 && group.Value.Count != 1))
            {
                return false;
            }

            int reject = Label();
            int other = atoms.Count == 0 ? reject : Label();
            var failures = matrix.Values.SelectMany(columns => columns.Values)
                .SelectMany(rows => rows).Select(row => row.Plan)
                .Where(plan => plan.Rejection is not null)
                .GroupBy(plan => (plan.Rejection!, plan.Frame))
                .ToDictionary(group => group.Key, group => (Label: Label(), Count: group.Count()));
            var incomplete = new List<(int Label, Expr.Case Choice)>();
            var groups = matrix.Reverse().Select(group => (group.Key, group.Value, Label: Label())).ToArray();
            owner.EmitTupleArityDispatch(reject, groups.Reverse().Select(group => (group.Key, group.Label)).ToArray(), typeFailure: other);
            foreach (var (width, columns, block) in groups)
            {
                Mark(block);
                owner.EmitTuplePart(0, 0, 2);
                if (width == 2)
                {
                    owner.EmitTuplePart(0, 1, 3);
                }

                Select(
                    2,
                    columns,
                    rows =>
                {
                    if (rows[0].Key is null)
                    {
                        Leaf(rows[0].Plan);

                        return;
                    }

                    if (width > 2)
                    {
                        for (int i = 1; i < width; i++)
                        {
                            owner.EmitTuplePart(0, i, i + 1);
                        }
                    }

                    var inner = new SortedDictionary<Atom, TupleChoiceLeaf>(AtomDispatchOrder);
                    foreach (var (key, plan) in rows)
                    {
                        inner.Add(key!, plan);
                    }

                    Select(width == 2 ? 3 : 2, inner, Leaf);
                }
                );
            }

            if (atoms.Count != 0)
            {
                Mark(other);
                Select(0, atoms, call => EmitRegisterTailCall(call));
            }

            Mark(reject);
            if (wrappers.Count > 0)
            {
                EmitOwnedRecordHeap(3 * wrappers.Count, 1);
                foreach (var part in wrappers.AsEnumerable().Reverse())
                {
                    owner.EmitTupleHeader(XRegisterTag, 2);
                    owner.LiteralOperand(part);
                    owner.Operand(XRegisterTag, 0);
                }
            }

            owner.instructions.WriteByte(Return);
            foreach (var (block, choice) in incomplete)
            {
                Mark(block);
                EmitCaseEnd(CaseSourceLocation(choice));
            }

            return true;

            void Select<T>(int register, SortedDictionary<Atom, T> cases, Action<T> action)
            {
                if (cases.Count == 1)
                {
                    var only = cases.First();
                    owner.EmitAtomTest(register, only.Key.Name, reject);
                    action(only.Value);

                    return;
                }

                var labels = cases.Reverse().Select(item => (item.Key, item.Value, Label: Label())).ToArray();
                EmitAtomMatrixSelection(register, reject, labels.Reverse().Select(row => (row.Key, row.Label)));
                foreach (var (_, target, label) in labels)
                {
                    Mark(label);
                    action(target);
                }
            }

            void Leaf(TupleChoiceLeaf plan)
            {
                int exhausted = 0;
                if (plan.Incomplete is { } choice)
                {
                    exhausted = Label();
                    incomplete.Add((exhausted, choice));
                }

                if (plan.Rejection is not { } result)
                {
                    plan.Emit(reject, 0, exhausted);

                    return;
                }

                var id = (result, plan.Frame);
                var (failure, uses) = failures[id];
                plan.Emit(reject, failure, exhausted);
                failures[id] = (failure, uses - 1);
                if (uses == 1)
                {
                    Mark(failure);
                    owner.EmitConstant(result, 0);
                    owner.EmitFrameReturn(plan.Frame);
                }
            }
        }

        private TupleChoiceLeaf? ReadTupleChoiceLeaf(
            Clause row,
            Erlang.Pattern.Variable context,
            Erlang.Pattern.Variable[] fields,
            Atom? key
        )
        {
            if (key is not null)
            {
                return row.Guard is null && row.Body is Expr.Case choice
                    ? fields.Length == 0
                        ? ReadWrappedFieldChoice(choice, context)
                        : ReadConvertedFieldChoice(choice, context, fields)
                    : null;
            }

            if (row.Body is not Expr.Call call)
            {
                return null;
            }

            if (row.Guard is null && call.Arguments is [
                Expr.Tuple { Items: [Expr.Literal prefix, Expr.Literal inserted, ..] } rebuilt, Expr.Variable forwarded
            ] && forwarded.Name == context.Name && rebuilt.Items.Count == fields.Length + 2
                && MatchesVariables(rebuilt.Items.Skip(2).ToArray(), fields)
                && TryResolveOrdinaryCallTarget(call, out var target))
            {
                return new((_, _, _) =>
                {
                    bool projected = fields.Length == 1;
                    EmitOwnedRecordHeap(rebuilt.Items.Count + 1, projected ? 4 : 2);
                    if (!projected)
                    {
                        for (int i = 0; i < fields.Length; i++)
                        {
                            owner.EmitTuplePart(0, i + 1, i == fields.Length - 1 ? 0 : i + 2);
                        }
                    }

                    owner.EmitTupleHeader(XRegisterTag, rebuilt.Items.Count);
                    owner.LiteralOperand(prefix.Value);
                    owner.LiteralOperand(inserted.Value);
                    for (int i = 0; i < fields.Length; i++)
                    {
                        owner.Operand(XRegisterTag, projected ? 3 : i == fields.Length - 1 ? 0 : i + 2);
                    }

                    EmitRegisterTailTarget(call with { Module = target }, 2);
                });
            }

            if (fields.Length != 1 || row.Guard is not null && !IsDirectStateBif(row.Guard, AutoImportNames.IsList, fields[0].Name)
                || ReadEntryCall(call, [string.Empty, context.Name, string.Empty, fields[0].Name]) is not { } tail)
            {
                return null;
            }

            return new((fail, _, _) =>
            {
                if (row.Guard is not null)
                {
                    owner.Op(IsList, LabelTag, fail);
                    owner.Operand(XRegisterTag, 3);
                }

                EmitRegisterTailCall(tail);
            });
        }

        private TupleChoiceLeaf? ReadWrappedFieldChoice(Expr.Case choice, Erlang.Pattern.Variable context)
        {
            if (choice is not
                {
                    Value: Expr.Call { Arguments: [Expr.Variable input] } call,
                    Clauses: [
                    {
                        Guard: null,
                        Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second] }],
                        Body: Expr.Tuple { Items: [Expr.Literal prefix, Expr.Variable selected] }
                    },
                    { Guard: null, Patterns: [var other], Body: var rejected }
                    ]
                } || context.Name != input.Name || !DistinctBindings(context, first, second)
                || selected.Name != first.Name && selected.Name != second.Name
                || !IsEffectWildcard(other) || !AttributeLiteral.TryNormalizeConstant(rejected, out var failure)
                || ReadClosedTupleOrAtomFailure(call) is null || ReadEntryCall(call, [string.Empty, context.Name]) is not { } plan)
            {
                return null;
            }

            return new(
                (_, fail, _) =>
            {
                EmitFrameAllocation(2, 0);
                EmitEntryCall(plan);
                owner.Op(IsTuple, LabelTag, fail);
                owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
                EmitOwnedRecordHeap(3, 1);
                owner.EmitTuplePart(0, selected.Name == first.Name ? 0 : 1, 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(prefix.Value);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(0);
            },
                failure
            );
        }

        private TupleChoiceLeaf? ReadConvertedFieldChoice(
            Expr.Case root,
            Erlang.Pattern.Variable state,
            Erlang.Pattern.Variable[] fields
        )
        {
            var names = fields.Append(state).Select(v => v.Name).ToHashSet(StringComparer.Ordinal);
            var choice = root;
            Expr.Call? producer = null;
            string source = fields[0].Name;
            Term? priorFailure = null;
            if (root is
                {
                    Value: Expr.Catch { Operand: Expr.Call transform },
                    Clauses: [
                    {
                        Patterns: [Erlang.Pattern.Variable produced],
                        Guard: Expr.GuardAlternatives { Items: [var list, var binary] },
                        Body: Expr.Case nested
                    },
                    { Guard: null, Patterns: [var other], Body: var rejected }
                    ]
                })
            {
                if (!MatchesVariables(transform.Arguments, fields) || !TryResolveOrdinaryCallTarget(transform, out var module)
                    || IsWildcard(produced) || !names.Add(produced.Name)
                    || !IsDirectStateBif(list, AutoImportNames.IsList, produced.Name)
                    || !IsDirectStateBif(binary, AutoImportNames.IsBinary, produced.Name)
                    || !IsEffectWildcard(other) || !AttributeLiteral.TryNormalizeConstant(rejected, out priorFailure))
                {
                    return null;
                }

                producer = transform with { Module = module };
                choice = nested;
                source = produced.Name;
            }
            else if (fields.Length != 1)
            {
                return null;
            }

            var operand = choice.Value;
            bool protect = operand is Expr.Catch;
            if (operand is Expr.Catch caught)
            {
                operand = caught.Operand;
            }

            if (operand is not Expr.Call
                {
                    Arguments: [
                    Expr.Variable value,
                    Expr.Literal mode,
                    Expr.Call { DynamicRemote: false, Function: AutoImportNames.Get, Arguments: [Expr.Literal key] } lookup
                    ]
                } convert || value.Name != source || !owner.ResolvesErlangBif(lookup)
                || !TryResolveOrdinaryCallTarget(convert, out var target) || choice.Clauses is not [var first, var second])
            {
                return null;
            }

            // One exit can reject a literal and forward everything else. The
            // dual case accepts a binary and may have an incomplete fallback.
            bool literalFirst = first.Patterns is [Erlang.Pattern.Literal];
            var success = literalFirst ? second : first;
            var failure = literalFirst ? first : second;
            if (success is not
                {
                    Patterns: [Erlang.Pattern.Variable result],
                    Body: Expr.Call { Arguments: [Expr.Variable payload, Expr.Variable saved] } forward
                } || IsWildcard(result) || !names.Add(result.Name)
                || result.Name != payload.Name || saved.Name != state.Name
                || !TryResolveOrdinaryCallTarget(forward, out var tail)
                || (literalFirst ? success.Guard is not null :
                    success.Guard is null || !IsDirectStateBif(success.Guard, AutoImportNames.IsBinary, result.Name))
                || failure is not { Guard: null, Patterns: [var alternative] }
                || !AttributeLiteral.TryNormalizeConstant(failure.Body, out var rejection)
                || priorFailure is not null && !priorFailure.Equals(rejection))
            {
                return null;
            }

            var atom = (alternative as Erlang.Pattern.Literal)?.Value as Atom;
            if (atom is null && !IsEffectWildcard(alternative))
            {
                return null;
            }

            int frame = 1 + (protect ? 1 : 0) + (producer is null ? 0 : 1);

            return new(
                (_, fail, exhausted) =>
            {
                EmitFrameAllocation(fields.Length + 3, frame);
                EmitFrameInitialization(1, frame - 1);
                SaveOutgoingX(1, 0);
                var previous = location;
                if (producer is not null)
                {
                    int handler = Label();
                    int alternativeTest = Label();
                    int accepted = Label();
                    owner.Op(CatchEnter, YRegisterTag, frame - 1);
                    owner.Operand(LabelTag, handler);
                    owner.EmitOrderedTailMoves(Enumerable.Range(0, fields.Length).Select(i => (i, i + 3)).ToList(), []);
                    previous = EmitBranchCall(producer, previous);
                    Mark(handler);
                    owner.Op(CatchEnd, YRegisterTag, frame - 1);
                    owner.Op(IsList, LabelTag, alternativeTest);
                    owner.Operand(XRegisterTag, 0);
                    owner.Op(Jump, LabelTag, accepted);
                    Mark(alternativeTest);
                    owner.Op(IsBinary, LabelTag, fail);
                    owner.Operand(XRegisterTag, 0);
                    Mark(accepted);
                }

                owner.EmitDictionaryLookup(2, key.Value);
                int caughtAt = protect ? Label() : 0;
                if (protect)
                {
                    owner.Op(CatchEnter, YRegisterTag, 1);
                    owner.Operand(LabelTag, caughtAt);
                }

                owner.EmitConstant(mode.Value, 1);
                if (producer is null)
                {
                    owner.MoveToX0(XRegisterTag, 3);
                }

                previous = EmitBranchCall(convert with { Module = target }, previous);
                if (protect)
                {
                    Mark(caughtAt);
                    owner.Op(CatchEnd, YRegisterTag, 1);
                }

                bool partial = !literalFirst && atom is not null;
                int next = literalFirst || partial ? Label() : fail;
                if (literalFirst)
                {
                    owner.EmitAtomTest(0, atom!.Name, next);
                    owner.EmitConstant(rejection, 0);
                    owner.EmitFrameReturn(frame);
                    Mark(next);
                }
                else
                {
                    owner.Op(IsBinary, LabelTag, next);
                    owner.Operand(XRegisterTag, 0);
                }

                ReloadOutgoingY(0, 1);
                EmitPreparedFrameTail(new EntryCall(
                    forward,
                    tail,
                    [],
                    []
                ), previous, frame);
                if (partial)
                {
                    Mark(next);
                    owner.EmitAtomTest(0, atom!.Name, exhausted);
                    owner.Op(Jump, LabelTag, fail);
                }
            },
                literalFirst && producer is null ? null : rejection,
                frame,
                !literalFirst && atom is not null ? choice : null
            );
        }
    }
}
