using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitSharedBooleanSuffix(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses.Count < 3
                || function.Clauses[^1] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable],
                    Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } miss }
                })
            {
                return false;
            }

            var keys = new List<Integer[]>();
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (row is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.List { Items: { Count: > 1 } items, Tail: Erlang.Pattern.Variable }],
                        Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }
                    }
                    || items.Any(item => item is not Erlang.Pattern.Literal { Value: Integer }))
                {
                    return false;
                }
                keys.Add(items.Cast<Erlang.Pattern.Literal>().Select(item => (Integer)item.Value).ToArray());
            }
            int length = keys.Min(key => key.Length);
            int left = 0;
            while (left < length && keys.All(key => key[left].Equals(keys[0][left])))
            {
                ++left;
            }
            int right = 0;
            while (left + right + 1 < length && keys.All(key => key[^(right + 1)].Equals(keys[0][^(right + 1)])))
            {
                ++right;
            }
            if (right == 0 || keys.Select(key => key[left]).Distinct().Count() != keys.Count)
            {
                return false;
            }

            var arms = keys.OrderByDescending(key => key[left].Value).ToArray();
            var shared = arms[^1];
            if (shared.Length != left + right + 1 || arms.SkipLast(1).Any(key => key.Length == shared.Length))
            {
                return false;
            }
            var labels = arms.Select(_ => Label()).ToArray();
            int fail = Label();
            for (int i = 0; i < left; ++i)
            {
                Read(shared[i]);
            }
            owner.EmitNonemptyList(0, fail);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.EmitMembershipSelect(1, fail, arms.Select((key, index) => ((Term)key[left], labels[index])).Reverse());
            for (int j = 0; j < arms.Length - 1; ++j)
            {
                Mark(labels[j]);
                for (int i = left + 1; i < arms[j].Length - right; ++i)
                {
                    Read(arms[j][i]);
                }
                if (j + 2 < arms.Length)
                {
                    JumpTo(labels[^1]);
                }
            }
            Mark(labels[^1]);
            for (int i = shared.Length - right; i < shared.Length - 1; ++i)
            {
                Read(shared[i]);
            }
            owner.EmitNonemptyList(0, fail);
            owner.Op(GetHead, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.ExactEqual, 2));
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(shared[^1]);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(Return);
            Mark(fail);
            owner.EmitLiteralReturn(miss);

            return true;

            void Read(Integer expected)
            {
                owner.EmitNonemptyList(0, fail);
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    0
                );
                owner.Op(ExactEqualTest, LabelTag, fail);
                owner.Operand(XRegisterTag, 1);
                owner.LiteralOperand(expected);
            }
        }

        private bool TryEmitPairReducer(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Clauses is not [
                { Guard: null, Patterns: [var nil, Erlang.Pattern.Variable empty], Body: Expr.Variable baseValue }, ..]
                || !IsEmptyListPattern(nil) || IsWildcard(empty) || empty.Name != baseValue.Name)
            {
                return false;
            }
            if (function.Clauses is [_,
                {
                    Guard: null, Patterns: [
                    Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b] }],
                        Tail: Erlang.Pattern.Variable rest
                    }, Erlang.Pattern.Variable carried],
                    Body: Expr.Call { Arguments: [Expr.Variable next, Expr.List { Items: [Expr.Call map], Tail: Expr.Variable acc }] } again
                }]
                && DistinctBindings(
                    a,
                    b,
                    rest,
                    carried
                ) && MatchesVariables(map.Arguments, a, b)
                && TryResolveOrdinaryCallTarget(map, out _) && TryResolveOrdinaryCallTarget(again, out _)
                && next.Name == rest.Name && acc.Name == carried.Name)
            {
                int end = Label();
                Unpack(end, failure, failure);
                EmitFrameAllocation(4, 2);
                SaveOutgoingX(3, 0);
                SaveOutgoingX(1, 1);
                owner.EmitTuplePart(2, 0, 0);
                owner.EmitTuplePart(2, 1, 1);
                var at = EmitBranchCall(map, location);
                EmitOwnedRecordHeap(ConsHeapWords, 1);
                owner.Op(PutList, XRegisterTag, 0);
                owner.Operand(YRegisterTag, 1);
                owner.Operand(XRegisterTag, 1);
                ReloadOutgoingY(0, 0);
                EmitBranchTail(again, 2, at);
                Mark(end);
                owner.EmitNilTest(XRegisterTag, 0, failure);
                ReturnAcc();

                return true;
            }
            if (function.Clauses is not [_,
                {
                    Guard: null, Patterns: [
                    Erlang.Pattern.List { Items: [AliasPattern alias], Tail: Erlang.Pattern.Variable tail }, Erlang.Pattern.Variable ignored],
                    Body: Expr.Variable original
                },
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable value] }],
                        Tail: Erlang.Pattern.Variable pending
                    }, Erlang.Pattern.Variable state],
                    Body: Expr.Call { Arguments: [Expr.Variable remaining, Expr.Call update] } step
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Literal marker], Tail: null },
                        Erlang.Pattern.Variable saved], Body: Expr.Variable prior
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable current],
                    Body: Expr.Call { Arguments: [Expr.Call normalize, Expr.Variable same] } retry
                }]
                || ReadEventRecord(alias) is not { Count: 2, Alias: { } item } record
                || item.Name != original.Name || !IndependentVariables([tail, ignored], item) || record.Fields.ContainsKey(tail.Name) || record.Fields.ContainsKey(ignored.Name)
                || marker.Value is not Atom || !DistinctBindings(
                    key,
                    value,
                    pending,
                    state
                )
                || !MatchesVariables(
                    update.Arguments,
                    key,
                    value,
                    state
                ) || remaining.Name != pending.Name
                || !TryResolveOrdinaryCallTarget(update, out _) || !TryResolveOrdinaryCallTarget(step, out _)
                || IsWildcard(saved) || prior.Name != saved.Name || !DistinctBindings(input, current)
                || !MatchesVariables(normalize.Arguments, input) || current.Name != same.Name
                || !TryResolveOrdinaryCallTarget(normalize, out _) || !TryResolveOrdinaryCallTarget(retry, out _))
            {
                return false;
            }

            int apply = Label();
            int atom = Label();
            int other = Label();
            int complete = Label();
            int fallback = Label();
            Unpack(other, atom, fallback);
            owner.EmitTuplePart(2, 0, 0);
            owner.EmitAtomTest(0, record.Tag.Name, apply);
            owner.MoveToX0(XRegisterTag, 2);
            owner.instructions.WriteByte(Return);
            Mark(apply);
            EmitFrameAllocation(4, 1);
            SaveOutgoingX(3, 0);
            owner.EmitTuplePart(2, 1, 2);
            owner.Op(Swap, XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            var previous = EmitBranchCall(update, location);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            EmitBranchTail(step, 1, previous);
            Mark(atom);
            owner.Op(ExactEqualTest, LabelTag, fallback);
            owner.Operand(XRegisterTag, 2);
            owner.LiteralOperand(marker.Value);
            owner.EmitNilTest(XRegisterTag, 3, fallback);
            JumpTo(complete);
            Mark(other);
            owner.EmitNilTest(XRegisterTag, 0, fallback);
            Mark(complete);
            ReturnAcc();
            Mark(fallback);
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(1, 0);
            previous = EmitBranchCall(normalize, location);
            ReloadOutgoingY(0, 1);
            EmitBranchTail(retry, 1, previous);

            return true;

            void Unpack(int end, int nonTuple, int wrongWidth)
            {
                owner.EmitNonemptyList(0, end);
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    3
                );
                owner.Op(IsTuple, LabelTag, nonTuple);
                owner.Operand(XRegisterTag, 2);
                owner.Op(TestArity, LabelTag, wrongWidth);
                owner.Operand(XRegisterTag, 2);
                owner.Operand(BeamWire.UnsignedTag, 2);
            }

            void ReturnAcc()
            {
                owner.MoveToX0(XRegisterTag, 1);
                owner.instructions.WriteByte(Return);
            }
        }
    }
}
