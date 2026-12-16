using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ContextCursorRow(
            Erlang.Pattern.Variable Owner,
            Erlang.Pattern.Variable Tail,
            Erlang.Pattern.Variable Context,
            Erlang.Pattern.Variable Accumulator,
            Integer[] Prefix,
            Erlang.Pattern.Variable? Head,
            Expr? Guard,
            Expr Body
        )
        {
            internal bool CanBind(params Erlang.Pattern.Variable[] bindings) =>
                Head is null ? DistinctBindings([Owner, Tail, Context, Accumulator, .. bindings])
                    : DistinctBindings([Owner, Tail, Context, Accumulator, Head, .. bindings]);

            internal (long Low, long High)? Bounds => Head is null ? null : CursorBounds(Guard, Head);

            internal bool HasPairInput(Expr.Call call) =>
                Head is not null && call.Arguments is [Expr.Variable rest, Expr.List { Tail: null, Items: [Expr.Variable item] }]
                    && rest.Name == Tail.Name && item.Name == Head.Name;

            internal Expr? AddedItem(Expr expression, Erlang.Pattern.Variable remainder)
            {
                if (expression is not Expr.Call
                    {
                        Arguments: [Expr.Variable owner, Expr.Variable rest, Expr.Variable context,
                        Expr.List { Items: [var item], Tail: Expr.Variable acc }]
                    }
                    || Owner.Name != owner.Name || remainder.Name != rest.Name || Context.Name != context.Name || Accumulator.Name != acc.Name)
                {
                    return null;
                }

                return item;
            }
        }

        private sealed class ContextTransitions(FunctionDefinition function)
        {
            internal HashSet<Expr.Call> BackEdges { get; } = new(ReferenceEqualityComparer.Instance);

            internal bool Track(Expr.Call call) =>
                call.Module is null && !call.DynamicRemote && call.Function == function.Name
                    && call.Arguments.Count == function.Arity && BackEdges.Add(call);
        }

        private static ContextCursorRow? ReadContextCursorRow(Clause clause)
        {
            if (clause.Patterns is not [Erlang.Pattern.Variable owner, Erlang.Pattern.List
                {
                    Items.Count: > 0,
                    Tail: Erlang.Pattern.Variable tail
                } pattern, Erlang.Pattern.Variable context, Erlang.Pattern.Variable acc])
            {
                return null;
            }
            var head = pattern.Items[^1] as Erlang.Pattern.Variable;
            var prefix = new List<Integer>();
            foreach (var item in pattern.Items.Take(pattern.Items.Count - (head is null ? 0 : 1)))
            {
                if (item is not Erlang.Pattern.Literal { Value: Integer key })
                {
                    return null;
                }
                prefix.Add(key);
            }
            var row = new ContextCursorRow(
                owner,
                tail,
                context,
                acc,
                prefix.ToArray(),
                head,
                clause.Guard,
                clause.Body
            );

            return row.CanBind() ? row : null;
        }

        private bool ReturnsCursorContext(Expr.Call call)
        {
            if (!ProvesCursorResult(call, [], 2) || !localFunctions.TryGetValue((call.Function, 4), out var target)
                || call.Module is not null || call.DynamicRemote)
            {
                return false;
            }

            return target.Clauses.All(row => row.Patterns[2] is Erlang.Pattern.Variable context && !IsWildcard(context)
                && Returns(row.Body, context.Name));

            bool Returns(Expr value, string name)
            {
                return value switch
                {
                    Expr.Tuple { Items: [Expr.Variable same, _] } => same.Name == name,
                    Expr.Case choice => choice.Clauses.All(row => Returns(row.Body, name)),
                    Expr.Call { Module: null, DynamicRemote: false, Arguments: [_, _, var forwarded, _] } retry
                        when retry.Function == target.Name => forwarded switch
                        {
                            Expr.Variable same => same.Name == name,
                            Expr.Binary
                            {
                                Operator: ErlangOperators.Plus, Left: Expr.Variable old,
                                Right: Expr.Literal { Value: Integer delta }
                            } => old.Name == name && delta.Value.Sign >= 0,
                            _ => false
                        },
                    Expr.Call exit => IsControlTransfer(exit.Function, exit.Arguments.Count)
                        && TryResolveOrdinaryCallTarget(exit, out var module, allowControlTransfer: true) && module == ErlangModuleNames.Module,
                    _ => false
                };
            }
        }

        private long? ReadCursorContextFloor(FunctionDefinition function, ContextTransitions transitions)
        {
            // A context can be forwarded as a parameter or re-enter from the first
            // element of a successful result. Every returning back edge must
            // preserve it or advance it, and the cycle must have an external seed.
            var work = new Stack<(FunctionDefinition Function, int Column)>();
            var seen = new HashSet<(string Name, int Arity, int Column)>();
            long? floor = null;
            work.Push((function, 2));
            while (work.TryPop(out var current))
            {
                var (definition, position) = current;
                if (!seen.Add((definition.Name, definition.Arity, position)))
                {
                    continue;
                }
                if (owner.IsDeclaredNative((definition.Name, definition.Arity))
                    || !HasOnlyLocalCalls(
                        definition,
                        definition.Arity,
                        (caller, site) =>
                    {
                        if (position == 2 && transitions.BackEdges.Contains(site))
                        {
                            return true;
                        }
                        if (site.Arguments[position] is Expr.Literal { Value: Integer n } && TermOrderLowerBound(n) is long start)
                        {
                            floor = floor is long previous ? Math.Min(previous, start) : start;

                            return true;
                        }
                        if (site.Arguments[position] is not Expr.Variable used)
                        {
                            return false;
                        }

                        foreach (var row in caller.Clauses)
                        {
                            if (row.Body is Expr.Try { Body: Expr.Call { Module: null, DynamicRemote: false, Arguments.Count: 4 } invoke } attempt
                                && invoke.Function == function.Name && attempt.Clauses.Any(branch =>
                                    ReferenceEquals(branch.Body, site) && branch.Patterns is [
                                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable first, _] }]
                                    && !IsWildcard(first) && first.Name == used.Name))
                            {
                                return true;
                            }
                            if (!ReferenceEquals(row.Body, site) && !(row.Body is Expr.Try guarded && ReferenceEquals(guarded.Body, site)))
                            {
                                continue;
                            }
                            for (int i = 0; i < row.Patterns.Count; ++i)
                            {
                                if (row.Patterns[i] is Erlang.Pattern.Variable formal && !IsWildcard(formal) && formal.Name == used.Name)
                                {
                                    work.Push((caller, i));

                                    return true;
                                }
                            }
                        }

                        return false;
                    }
                    ))
                {
                    return null;
                }
            }

            return floor;
        }

        private void EmitContextCursorEnd(
            int failure,
            Expr.Binary increment,
            Integer step,
            long? floor
        )
        {
            owner.EmitNilTest(XRegisterTag, 1, failure);
            var at = location;
            owner.EmitArithmeticLine(increment.SourceLine, ref at);
            EmitCheckedArithmetic(increment.Operator, 4);
            if (floor.HasValue)
            {
                owner.EmitTypedRegister(2, IntegerTypeBits, lower: floor);
            }
            else
            {
                owner.Operand(XRegisterTag, 2);
            }
            owner.LiteralOperand(step);
            owner.Operand(XRegisterTag, 0);
            EmitOwnedRecordHeap(3, 4);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 3);
            owner.instructions.WriteByte(Return);
        }

        private void EmitContextFrame(
            int slots,
            int live,
            bool preserveTail = false,
            bool cons = true
        )
        {
            EmitFrameAllocation(live, slots, cons ? ConsHeapWords : 0);
            if (preserveTail)
            {
                SaveOutgoingX(1, 0);
            }
            else if (slots > 3)
            {
                EmitFrameInitialization(0, slots - 3);
            }
            SaveOutgoingX(3, slots - 3);
            SaveOutgoingX(2, slots - 2);
            SaveOutgoingX(0, slots - 1);
        }

        private BeamSourceLocation EmitContextScanCall(Expr.Call read, int slots, bool prefixed)
        {
            EmitContextFrame(slots, prefixed ? 7 : 5);
            if (!prefixed)
            {
                owner.MoveToX0(XRegisterTag, 1);
            }
            EmitBranchCons(() => owner.Operand(XRegisterTag, prefixed ? 5 : 4), null, 1);
            if (prefixed)
            {
                owner.MoveToX0(XRegisterTag, 6);
            }

            return EmitBranchCall(read, location);
        }

        private void EmitContextCons(int value, int slot)
        {
            owner.Op(PutList, XRegisterTag, value);
            owner.Operand(YRegisterTag, slot);
            owner.Operand(XRegisterTag, 3);
        }

        private void EmitContextResume(Expr.Call resume, int slots, BeamSourceLocation at)
        {
            ReloadOutgoingY(slots - 2, 2);
            ReloadOutgoingY(slots - 1, 0);
            EmitRetiredBranch(resume, slots, at);
        }

        private Action? ReadContextRangeAction(ContextCursorRow row, ContextTransitions transitions)
        {
            if (row.Body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable start, Erlang.Pattern.Variable end] },
                        Value: Expr.Call read
                    }, Expr.Call resume]
                }
                || !row.CanBind(start, end) || !row.HasPairInput(read) || !TryResolveOrdinaryCallTarget(read, out _)
                || !ProvesCursorResult(read, [], 2) || !transitions.Track(resume)
                || row.AddedItem(resume, end) is not Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable line, var value] }
                || row.Context.Name != line.Name)
            {
                return null;
            }
            bool prefixed = row.Prefix.Length != 0;
            if (value is Expr.Variable variable && variable.Name == start.Name)
            {
                return () =>
                {
                    var at = EmitContextScanCall(read, 3, prefixed);
                    EmitOwnedRecordHeap(4 + ConsHeapWords, 1);
                    owner.EmitTuplePart(0, 0, 1);
                    owner.EmitTupleHeader(XRegisterTag, 3, 1);
                    owner.LiteralOperand(tag.Value);
                    owner.Operand(YRegisterTag, 1);
                    owner.Operand(XRegisterTag, 1);
                    EmitContextCons(1, 0);
                    owner.EmitTuplePart(0, 1, 1);
                    EmitContextResume(resume, 3, at);
                };
            }
            bool negate = value is Expr.Unary { Operator: ErlangOperators.Minus };
            var transform = value is Expr.Unary { Operator: ErlangOperators.Minus } unary ? unary.Operand : value;
            if (transform is not Expr.Call { Function: AutoImportNames.ListToInteger } number
                || !owner.ResolvesErlangBif(number) || !MatchesVariables(number.Arguments, start))
            {
                return null;
            }

            return () =>
            {
                var at = EmitContextScanCall(read, 4, prefixed);
                owner.EmitTuplePart(0, 0, 1);
                SaveOutgoingX(0, 0);
                owner.MoveToX0(XRegisterTag, 1);
                at = EmitBranchCall(number with { Module = ErlangModuleNames.Module }, at);
                if (negate)
                {
                    owner.EmitArithmeticLine(((Expr.Unary)value).SourceLine, ref at);
                    EmitUnaryGc(ErlangOperators.Minus, 1);
                    owner.EmitTypedRegister(0, IntegerTypeBits);
                    owner.Operand(XRegisterTag, 0);
                }
                EmitOwnedRecordHeap(4 + ConsHeapWords, 1);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(tag.Value);
                owner.Operand(YRegisterTag, 2);
                owner.Operand(XRegisterTag, 0);
                EmitContextCons(0, 1);
                owner.EmitTuplePart(
                    0,
                    1,
                    1,
                    YRegisterTag
                );
                EmitContextResume(resume, 4, at);
            };
        }

        private bool PlanClassifiedContext(
            ContextCursorRow row,
            ContextTransitions transitions,
            CursorBlock start,
            CursorFlow flow
        )
        {
            if (row.Body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable field, Erlang.Pattern.Variable end] },
                        Value: Expr.Call read
                    }, Expr.Case { Value: Expr.Call test } cases]
                }
                || !row.CanBind(field, end) || !row.HasPairInput(read) || !MatchesVariables(test.Arguments, field)
                || !TryResolveOrdinaryCallTarget(read, out _) || !TryResolveOrdinaryCallTarget(test, out _)
                || !ProvesCursorResult(read, [], 2) || cases.Clauses.Count < 3)
            {
                return false;
            }
            var arms = new Dictionary<Atom, CursorBlock>();
            foreach (var branch in cases.Clauses)
            {
                if (branch is not { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }], Body: Expr.Call resume }
                    || !transitions.Track(resume) || row.AddedItem(resume, end) is not Expr.Tuple item)
                {
                    return false;
                }
                Term? tag = null;
                if (item.Items is [Expr.Literal literal, Expr.Variable context, Expr.Variable name]
                    && context.Name == row.Context.Name && name.Name == field.Name)
                {
                    tag = literal.Value;
                }
                else if (!MatchesVariables(item.Items, field, row.Context))
                {
                    return false;
                }
                if (!arms.TryAdd(
                    key,
                    new CursorBlock(() =>
                {
                    EmitOwnedRecordHeap(item.Items.Count + 1 + ConsHeapWords, 0);
                    owner.EmitTupleHeader(XRegisterTag, item.Items.Count);
                    if (tag is not null)
                    {
                        owner.LiteralOperand(tag);
                    }
                    else
                    {
                        owner.Operand(YRegisterTag, 1);
                    }
                    owner.Operand(YRegisterTag, 3);
                    if (tag is not null)
                    {
                        owner.Operand(YRegisterTag, 1);
                    }
                    EmitContextCons(0, 2);
                    ReloadOutgoingY(0, 1);
                    EmitContextResume(resume, 5, location);
                })
                    { Incoming = true }
                ))
                {
                    return false;
                }
            }
            var returned = new HashSet<Atom>();
            if (!HasFixedCallResult(test, body =>
            {
                if (body is not Expr.Literal { Value: Atom value })
                {
                    return false;
                }
                returned.Add(value);

                return true;
            }) || !returned.SetEquals(arms.Keys))
            {
                return false;
            }
            var order = arms.OrderBy(pair => pair.Key, Comparer<Atom>.Create(CompareAtoms)).ToArray();
            var guard = start.Emit!;
            start.Emit = () =>
            {
                guard();
                var at = EmitContextScanCall(read, 5, false);
                EmitSavedTupleField(
                    XRegisterTag,
                    0,
                    0,
                    1
                );
                EmitSavedTupleField(
                    XRegisterTag,
                    0,
                    1,
                    0
                );
                ReloadOutgoingY(1, 0);
                EmitBranchCall(test, at);
                owner.EmitMembershipSelect(
                    0,
                    order[0].Value.Label,
                    order.Skip(1).Select(pair => ((Term)pair.Key, pair.Value.Label)),
                    AtomTypeBits
                );
            };
            foreach (var pair in order.Reverse())
            {
                flow.Place(pair.Value);
            }

            return true;
        }
    }
}
