using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitLiteralHeadExpansion(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                _, _, ..,
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable item], Tail: Erlang.Pattern.Variable tail }],
                    Body: Expr.List { Items: [Expr.Variable copied], Tail: Expr.Call otherwise }
                },
                { Guard: null, Patterns: [var empty], Body: var nil }
            ]
                || !DistinctBindings(item, tail) || copied.Name != item.Name || !Self(otherwise, tail)
                || !IsEmptyListPattern(empty) || !IsNilExpression(nil))
            {
                return false;
            }

            var choices = new Dictionary<Integer, (Expr.Call Tail, Term[] Head)>();
            foreach (var row in function.Clauses.SkipLast(2))
            {
                if (row is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Literal { Value: Integer key }], Tail: Erlang.Pattern.Variable rest }],
                        Body: Expr.List { Items.Count: > 0, Tail: Expr.Call recurse } list
                    }
                    || IsWildcard(rest) || !Self(recurse, rest) || choices.ContainsKey(key))
                {
                    return false;
                }

                var terms = new List<Term>();
                foreach (var expr in list.Items)
                {
                    if (!TryFoldSourceConstant(expr, out var term))
                    {
                        return false;
                    }
                    terms.Add(term);
                }
                choices.Add(key, (recurse, terms.ToArray()));
            }

            var arms = choices.OrderByDescending(p => p.Key.Value).Select(p => (p.Key, p.Value, Target: Label())).ToArray();
            int preserve = Label();
            int end = Label();
            owner.EmitNonemptyList(0, end);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.EmitMembershipSelect(1, preserve, arms.Reverse().Select(a => ((Term)a.Key, a.Target)));
            foreach (var arm in arms)
            {
                Mark(arm.Target);
                EmitFrameAllocation(1, 0);
                EmitBranchCall(arm.Value.Tail, location);
                EmitOwnedRecordHeap(arm.Value.Head.Length * ConsHeapWords, 1);
                foreach (var value in arm.Value.Head.Reverse())
                {
                    EmitBranchCons(() => owner.LiteralOperand(value), 0, 0);
                }
                owner.EmitFrameReturn(0);
            }

            Mark(preserve);
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(1, 0);
            EmitBranchCall(otherwise, location);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
            owner.EmitFrameReturn(1);

            Mark(end);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            owner.instructions.WriteByte(Return);

            return true;

            bool Self(Expr.Call call, Erlang.Pattern.Variable rest) => HasOrdinaryClosedTryTarget(call)
                && call.Function == function.Name && MatchesVariables(call.Arguments, rest);
        }

        private bool TryEmitGuardedListConversions(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 2 || function.Clauses.Count < 2)
            {
                return false;
            }

            var conversions = new SortedDictionary<Atom, EntryCall[]>(AtomDispatchOrder);
            foreach (var row in function.Clauses)
            {
                if (row is not
                    {
                        Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Literal { Value: Atom key }],
                        Guard: Expr.Call guard
                    }
                    || IsWildcard(input) || !IsListGuard(guard, input.Name) || !owner.ResolvesErlangBif(guard))
                {
                    return false;
                }

                EntryCall[]? path = row.Body is Expr.Variable same && same.Name == input.Name
                    ? [] : ReadProjectionChain(row.Body, input.Name);
                if (path is null || !conversions.TryAdd(key, path))
                {
                    return false;
                }
            }

            var arms = conversions.Reverse().Select(p => (p.Key, p.Value, Target: Label())).ToArray();
            EmitAtomMatrixSelection(1, failure, arms.Reverse().Select(a => (a.Key, a.Target)));
            foreach (var (_, calls, label) in arms)
            {
                Mark(label);
                owner.Op(IsList, LabelTag, failure);
                owner.Operand(XRegisterTag, 0);
                if (calls.Length == 0)
                {
                    owner.instructions.WriteByte(Return);
                }
                else if (calls.Length == 1)
                {
                    var target = calls[0];
                    EmitRegisterTailTarget(target.Call with { Module = target.Module }, 1);
                }
                else
                {
                    EmitFrameAllocation(1, 0);
                    var at = EmitProjectionChain(calls[..^1]);
                    EmitPreparedFrameTail(calls[^1], at, 0);
                }
            }

            return true;
        }

        private bool TryEmitSplitAndWrap(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Literal { Value: Atom splitKey }],
                    Body: Expr.Case
                    {
                        Value: Expr.Call
                        {
                            Module: ListModuleNames.Module, DynamicRemote: false, Function: ListModuleNames.SplitWith,
                            Arguments: [Expr.Fun { SelfName: null, Clauses.Count: > 0 } predicate, Expr.Variable tested]
                        } split,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [var ignored, var nil] }],
                            Body: Expr.Variable original
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second] }],
                            Body: Expr.List list
                        }
                        ]
                    }
                },
                _, _, ..,
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable fallback, Erlang.Pattern.Literal { Value: Atom identity }],
                    Body: Expr.Variable same
                }
            ]
                || !DistinctBindings(input, first, second) || tested.Name != input.Name || original.Name != input.Name
                || !IsEffectWildcard(ignored) || !IsEmptyListPattern(nil) || splitKey.Equals(identity)
                || fallback.Name != same.Name || IsWildcard(fallback)
                || !predicate.Clauses.All(c => c is { Guard: null, Patterns: [_], Body: Expr.Literal }
                    && (IsEffectWildcard(c.Patterns[0]) || c.Patterns[0] is Erlang.Pattern.Literal))
                || ReadForwardedAtomDomain(function, 1) is not { } domain || !domain.SetEquals([splitKey, identity])
                || ReadDeferredCells(
                    list,
                    expr => expr is Expr.Variable value
                    ? value.Name == first.Name ? new(XRegisterTag, 0) : value.Name == second.Name ? new(XRegisterTag, 1) : null
                    : null
                ) is not { } result)
            {
                return false;
            }

            var branches = new Dictionary<Integer, Action>();
            foreach (var row in function.Clauses.Skip(1).SkipLast(1))
            {
                if (row is not { Guard: null, Patterns: [AliasPattern alias, var any] }
                    || !TryReadPatternAlias(alias, out var whole, out var shape) || IsWildcard(whole) || !IsEffectWildcard(any)
                    || shape is not Erlang.Pattern.List { Items: [Erlang.Pattern.Literal { Value: Integer key }], Tail: { } rest }
                    || !IsEffectWildcard(rest) || branches.ContainsKey(key))
                {
                    return false;
                }

                if (row.Body is Expr.Call { Arguments: [Expr.Variable forwarded, Expr.Literal next] } again
                    && HasOrdinaryClosedTryTarget(again) && again.Function == function.Name
                    && forwarded.Name == whole.Name && next.Value.Equals(splitKey))
                {
                    branches.Add(key, () =>
                    {
                        owner.EmitConstant(next.Value, 1);
                        EmitRegisterTailTarget(again, 2);
                    });
                }
                else if (row.Body is Expr.List output && ReadWrappedDifference(output, whole) is { } emit)
                {
                    branches.Add(key, emit);
                }
                else
                {
                    return false;
                }
            }

            int normal = Label();
            int nonempty = Label();
            int direct = Label();
            owner.EmitAtomTest(1, splitKey.Name, normal);
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 1);
            owner.EmitClosureHeap(0, 1, 1);
            SaveOutgoingX(0, 0);
            EmitGeneralClosure(predicate, heapChecked: true);
            ReloadOutgoingY(0, 1);
            EmitBranchCall(split, location);
            owner.EmitTuplePart(0, 1, 1);
            owner.Op(IsNil, LabelTag, nonempty);
            owner.EmitTypedRegister(1, ProperListTypeBits);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);
            Mark(nonempty);
            EmitOwnedRecordHeap(ConsHeapWords * result.Head.Length, 2);
            owner.EmitTuplePart(0, 0, 0);
            EmitDeferredCells(result, 0, reserve: false);
            owner.EmitFrameReturn(1);

            Mark(normal);
            var arms = branches.OrderByDescending(p => p.Key.Value).Select(p => (p.Key, p.Value, Entry: Label())).ToArray();
            owner.EmitNonemptyList(0, direct);
            owner.Op(GetHead, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.EmitMembershipSelect(1, direct, arms.Reverse().Select(a => ((Term)a.Key, a.Entry)));
            foreach (var (_, action, entry) in arms)
            {
                Mark(entry);
                action();
            }
            Mark(direct);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private Action? ReadWrappedDifference(Expr.List list, Erlang.Pattern.Variable input)
        {
            Expr.Binary? operation = null;
            Term? subtract = null;
            var result = ReadDeferredCells(
                list,
                expression =>
            {
                if (operation is not null || expression is not Expr.Binary
                    {
                        Operator: ErlangOperators.SubtractList, Left: Expr.Variable target
                    } difference
                    || target.Name != input.Name || !TryFoldSourceConstant(difference.Right, out var suffix))
                {
                    return null;
                }
                operation = difference;
                subtract = suffix;

                return new(XRegisterTag, 0);
            }
            );
            if (operation is null || subtract is null || result is null)
            {
                return null;
            }

            return () =>
            {
                EmitFrameAllocation(1, 0);
                owner.EmitConstant(subtract, 1);
                var at = location;
                owner.EmitArithmeticLine(operation.SourceLine, ref at);
                Call(ErlangModuleNames.Module, operation.Operator, 2);
                EmitDeferredCells(result, 0);
                owner.EmitFrameReturn(0);
            };
        }
    }
}
