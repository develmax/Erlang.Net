using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Follow normal return edges, including mutual recursion. Values
        // returned by raising edges cannot justify deleting a type test.
        private bool EveryLocalExit(Expr.Call entry, Func<Expr, bool> accepts)
        {
            var pending = new Stack<Expr>();
            var visited = new HashSet<(string, int)>();
            bool seeded = false;
            pending.Push(entry);
            while (pending.TryPop(out var value))
            {
                switch (value)
                {
                    case Expr.Sequence { Items: [.., var last] }:
                        pending.Push(last);
                        break;
                    case Expr.Case decision:
                        foreach (var row in decision.Clauses)
                        {
                            pending.Push(row.Body);
                        }

                        break;
                    case Expr.Call call when HasOrdinaryClosedTryTarget(call):
                        var key = (call.Function, call.Arguments.Count);
                        if (visited.Add(key))
                        {
                            foreach (var row in localFunctions[key].Clauses)
                            {
                                pending.Push(row.Body);
                            }
                        }

                        break;
                    default:
                        if (!accepts(value))
                        {
                            return false;
                        }

                        seeded = true;
                        break;
                }
            }

            return seeded;
        }

        private bool IsAtomOrList(Expr value) => value is Expr.Call reverse && IsListReverse(reverse)
            || TryFoldSourceConstant(value, out var literal) && literal is Atom or Nil or Cons;

        private bool ReturnsPairWithListOrAtom(Expr.Call call, int index) =>
            EveryLocalExit(
                call,
                value => value is Expr.Tuple { Items.Count: 2 } pair && IsAtomOrList(pair.Items[index])
                || value is Expr.Literal { Value: TupleTerm { Items.Count: 2 } constant }
                && constant.Items[index] is Atom or Cons or Nil
            );

        private bool ReturnsListOrTaggedPair(Expr.Call call, Atom tag) =>
            EveryLocalExit(
                call,
                value => value is Expr.Call list && IsListReverse(list)
                || value is Expr.Tuple { Items: [Expr.Literal literal, _] } && tag.Equals(literal.Value)
                || TryFoldSourceConstant(value, out var term) && (term is Nil or Cons
                    || term is TupleTerm { Items: [Atom atom, _] } && tag.Equals(atom))
            );

        private bool IsSinglePrepend(Expr value, Term key, string tail)
        {
            return value switch
            {
                Expr.List { Items: [var head], Tail: Expr.Variable rest } =>
                    rest.Name == tail && TryFoldSourceConstant(head, out var item) && key.Equals(item),
                Expr.Binary { Operator: ErlangOperators.Append, Left: var prefix, Right: Expr.Variable rest } =>
                    rest.Name == tail && TryFoldSourceConstant(prefix, out var list)
                        && list is Cons { Head: var item, Tail: Nil } && key.Equals(item),
                _ => false
            };
        }

        // The original pair survives through all rejection edges. Only
        // the second element crosses the call in a successful prefix arm.
        private bool TryEmitPairPrefixCase(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Case
                    {
                        Value: Expr.Call select, Clauses: [var identity,
                        { Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [var a, var b] }], Body: var implicitValue },
                        ..,
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [var nil, Erlang.Pattern.Variable only] }],
                            Body: Expr.Tuple { Items: [Expr.Variable same, var last] }
                        }]
                    } choice
                }]
                || choice.Clauses.Count < 5 || !DistinctBindings(input, only) || only.Name != same.Name
                || !MatchesVariables(select.Arguments, input) || !HasOrdinaryClosedTryTarget(select)
                || !IsEmptyListPattern(a) || !IsEmptyListPattern(b) || !IsEmptyListPattern(nil)
                || !TryFoldSourceConstant(implicitValue, out var empty) || !TryFoldSourceConstant(last, out var fallback)
                || ReadPairIdentity(identity, input) is not { } error || !ReturnsPairWithListOrAtom(select, 1))
            {
                return false;
            }

            var rows = new SortedDictionary<System.Numerics.BigInteger, (Integer Key, Expr.Call Call, Term Seed)>();
            foreach (var row in choice.Clauses.Skip(2).SkipLast(1))
            {
                if (row is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        { Items: [var prefix, Erlang.Pattern.Variable value] }], Body: Expr.Case
                        {
                            Value: Expr.Call { Arguments: [Expr.Variable suffix, var init] } call,
                            Clauses: [var pass,
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Variable result],
                                Body: Expr.Tuple { Items: [Expr.Variable original, var wrapped] }
                            }]
                        }
                    }
                    || ReadRetainedPrefix(prefix) is not { Prefix: [Integer key], Tail: var tail }
                    || !DistinctBindings(
                        input,
                        value,
                        tail,
                        result
                    ) || value.Name != original.Name
                    || suffix.Name != tail.Name || !TryFoldSourceConstant(init, out var seed)
                    || !IsSinglePrepend(wrapped, key, result.Name)
                    || ReadPairIdentity(
                        pass,
                        input,
                        value,
                        tail
                    ) is not { } tag
                    || !HasOrdinaryClosedTryTarget(call) || !ReturnsListOrTaggedPair(call, tag)
                    || !rows.TryAdd(key.Value, (key, call, seed)))
                {
                    return false;
                }
            }

            var blocks = rows.Values.Reverse().Select(row => (row.Key, row.Call, row.Seed, Entry: Label())).ToArray();
            int other = Label();
            int checkNil = Label();
            int nonempty = Label();
            int fail = Label();
            EmitFrameAllocation(1, 1);
            EmitFrameInitialization(0, 1);
            var at = EmitBranchCall(select, location);
            owner.EmitTuplePart(0, 0, 1);
            ProjectResultSlot(1, 0);
            EmitProjectList(
                1,
                2,
                1,
                other
            );
            EmitLiteralBranches(2, fail, blocks.Select(block => ((Term)block.Key, block.Entry)).ToArray());
            foreach (var block in blocks)
            {
                int wrap = Label();
                Mark(block.Entry);
                owner.MoveToX0(XRegisterTag, 1);
                owner.EmitConstant(block.Seed, 1);
                EmitBranchCall(block.Call, at);
                owner.Op(IsTuple, LabelTag, wrap);
                owner.EmitTypedRegister(0, ProperListTypeBits | TupleTypeBits);
                owner.EmitFrameReturn(1);
                Mark(wrap);
                EmitOwnedRecordHeap(3 + ConsHeapWords, 1);
                EmitBranchCons(() => owner.LiteralOperand(block.Key), 0, 0);
                owner.EmitTagMatchTuple(0, (YRegisterTag, 0), (XRegisterTag, 0));
                owner.EmitFrameReturn(1);
            }

            Mark(other);
            owner.Op(IsAtom, LabelTag, checkNil);
            owner.Operand(XRegisterTag, 1);
            owner.Op(ExactEqualTest, LabelTag, fail);
            owner.EmitTypedRegister(1, AtomTypeBits);
            owner.LiteralOperand(error);
            owner.EmitFrameReturn(1);

            Mark(checkNil);
            owner.EmitNilTest(XRegisterTag, 1, fail);
            owner.Op(IsNil, LabelTag, nonempty);
            owner.EmitTypedRegister(0, AtomTypeBits | ProperListTypeBits, registerTag: YRegisterTag);
            owner.EmitConstant(empty, 0);
            owner.EmitFrameReturn(1);
            Mark(nonempty);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(YRegisterTag, 0);
            owner.LiteralOperand(fallback);
            owner.EmitFrameReturn(1);
            EmitBinaryCaseFailure(choice, fail, 0);

            return true;
        }
    }
}
