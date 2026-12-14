using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitKeyArgumentPrefix(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity == 0 || function.Arity + 1 >= FirstReservedXRegister
                || function.Clauses is not [
                {
                    Guard: null, Body: Expr.If
                    {
                        Clauses: [
                        { Guard: var atom, Body: Expr.Call direct },
                        { Guard: var tuple, Body: Expr.Call { Arguments: [Expr.Call key, ..] } projected },
                        { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: Expr.Variable fallback }]
                    }
                } row]
                || !HasUnconditionalParameters(row))
            {
                return false;
            }

            var inputs = row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            int result = Array.FindIndex(inputs, input => input.Name == fallback.Name);
            if (result < 0 || !DistinctBindings(inputs) || !IsUnaryBif(atom, AutoImportNames.IsAtom, inputs[0])
                || !IsTupleKeySize(tuple, inputs[0].Name) || !IsFirstTupleKey(key, inputs[0].Name)
                || !MatchesVariables(direct.Arguments, [inputs[0], .. inputs])
                || !MatchesVariables(projected.Arguments.Skip(1).ToArray(), inputs)
                || !TryResolveOrdinaryCallTarget(direct, out _) || !TryResolveOrdinaryCallTarget(projected, out _))
            {
                return false;
            }

            int second = Label();
            int other = Label();
            EmitProjectionTest(IsAtom, 0, second);
            Shift();
            EmitPreparedTail(direct, location);
            Mark(second);
            EmitTupleKeySize(0, function.Arity, other);
            owner.EmitCallLine(key, location);
            Shift();
            EmitFirstTupleKey(0, 0, 0);
            EmitPreparedTail(projected, CallLocation(key, location));
            Mark(other);
            if (result != 0)
            {
                owner.MoveToX0(XRegisterTag, result);
            }
            owner.instructions.WriteByte(Return);

            return true;

            void Shift()
            {
                for (int index = function.Arity; index > 0; index--)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        index - 1,
                        XRegisterTag,
                        index
                    );
                }
            }
        }

        private bool TryEmitKeyedConsVisit(FunctionDefinition function, int failure)
        {
            int count = function.Arity;
            if (!CanEmitClosedTryTuple(function) || count < 2 || count + 1 >= FirstReservedXRegister
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [.., Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail
                    }] patterns, Body: Expr.If
                    {
                        Clauses: [
                        { Guard: var atom, Body: Expr.Call direct },
                        { Guard: var tuple, Body: Expr.Call converted },
                        {
                            Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                            Body: Expr.List { Items: [Expr.Variable saved], Tail: Expr.Call recur }
                        }]
                    }
                },
                { Guard: null, Patterns: [.., var nil] end, Body: var empty }]
                || !IsEmptyListPattern(nil) || !IsNilExpression(empty) || !IndependentVariables(end.SkipLast(1))
                || !IndependentVariables(patterns.SkipLast(1), head, tail)
                || !IsThreadEdge(recur, function) || saved.Name != head.Name
                || !TryResolveOrdinaryCallTarget(direct, out _) || !TryResolveOrdinaryCallTarget(converted, out _))
            {
                return false;
            }

            Erlang.Pattern.Variable[] cursor = [.. patterns.SkipLast(1).Cast<Erlang.Pattern.Variable>(), tail];
            int inserted = Array.FindIndex(direct.Arguments.ToArray(), arg => arg is Expr.Variable item && item.Name == head.Name);
            if (!DistinctBindings([head, .. cursor]) || inserted < 0 || inserted >= count
                || !MatchesVariables(direct.Arguments.Where((_, i) => i != inserted).ToArray(), cursor)
                || !MatchesVariables(converted.Arguments.Where((_, i) => i != inserted).ToArray(), cursor)
                || converted.Arguments[inserted] is not Expr.Call transform || !MatchesVariables(transform.Arguments, head)
                || !TryResolveOrdinaryCallTarget(transform, out _) || !MatchesVariables(recur.Arguments, cursor)
                || !IsKeyComparison(
                    atom,
                    head.Name,
                    cursor[0].Name,
                    false
                )
                || !IsKeyComparison(
                    tuple,
                    head.Name,
                    cursor[0].Name,
                    true
                ))
            {
                return false;
            }

            int second = Label();
            int retain = Label();
            int done = Label();
            int scratch = count + 1;
            owner.EmitNonemptyList(count - 1, done);
            owner.EmitListParts(
                count - 1,
                XRegisterTag,
                count,
                XRegisterTag,
                count - 1
            );
            EmitProjectionTest(IsAtom, count, second);
            owner.Op(ExactEqualTest, LabelTag, second);
            owner.EmitTypedRegister(count, AtomTypeBits);
            owner.Operand(XRegisterTag, 0);
            for (int i = count; i > inserted; i--)
            {
                owner.Op(Swap, XRegisterTag, i - 1);
                owner.Operand(XRegisterTag, i);
            }
            EmitPreparedTail(direct, location);

            Mark(second);
            EmitTupleKeySize(count, scratch, retain);
            EmitFirstTupleKey(count, scratch, retain);
            owner.Op(ExactEqualTest, LabelTag, retain);
            owner.Operand(XRegisterTag, scratch);
            owner.Operand(XRegisterTag, 0);
            EmitFrameAllocation(count + 1, count);
            for (int i = count - 1; i >= 0; i--)
            {
                SaveOutgoingX(i, count - 1 - i);
            }
            owner.MoveToX0(XRegisterTag, count);
            var at = EmitBranchCall(transform, location);
            if (inserted != 0)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    inserted
                );
            }
            for (int i = count - 1; i >= 0; i--)
            {
                Load(count - 1 - i, i < inserted ? i : i + 1);
            }
            EmitRetiredBranch(converted, count, at);

            Mark(retain);
            EmitFrameAllocation(count + 1, 1);
            SaveOutgoingX(count, 0);
            EmitBranchCall(recur, location);
            EmitSavedConsResult();
            Mark(done);
            owner.EmitNilTest(XRegisterTag, count - 1, failure);
            owner.EmitConstant(Nil.Value, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitComparedConsTail(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity < 2 || function.Arity >= FirstReservedXRegister
                || function.Clauses is not [
                {
                    Guard: null, Body: Expr.If
                    {
                        Clauses: [
                        {
                            Guard: Expr.Binary
                            {
                                Operator: ErlangOperators.ExactEqual, Left: Expr.Variable left, Right: Expr.Variable right
                            },
                            Body: Expr.List { Items: [Expr.Variable accepted], Tail: Expr.Call tail }
                        },
                        {
                            Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                            Body: Expr.List { Items: [Expr.Variable rejected], Tail: Expr.Variable rest }
                        }]
                    }
                } row] || !HasUnconditionalParameters(row) || !TryResolveOrdinaryCallTarget(tail, out _))
            {
                return false;
            }

            var inputs = row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            int first = Index(left);
            int second = Index(right);
            int saved = Index(accepted);
            int keep = Index(rejected);
            int last = Index(rest);
            if (!DistinctBindings(inputs) || first < 0 || second < 0 || first == second
                || saved < 0 || keep < 0 || last < 0 || !MatchesVariables(tail.Arguments, inputs[0], inputs[last]))
            {
                return false;
            }

            int shape = ReadForwardedKeyShape(function, first, allowKeyGuards: true);
            int other = Label();
            owner.Op(ExactEqualTest, LabelTag, other);
            if (shape != 0)
            {
                owner.EmitTypedRegister(first, shape);
            }
            else
            {
                owner.Operand(XRegisterTag, first);
            }
            owner.Operand(XRegisterTag, second);

            EmitFrameAllocation(function.Arity, 1);
            SaveOutgoingX(saved, 0);
            if (last != 1)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    last,
                    XRegisterTag,
                    1
                );
            }
            EmitBranchCall(tail, location);
            EmitSavedConsResult();
            Mark(other);
            EmitOwnedRecordHeap(ConsHeapWords, Math.Max(keep, last) + 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, keep), last, 0);
            owner.instructions.WriteByte(Return);

            return true;

            int Index(Expr.Variable value) => Array.FindIndex(inputs, input => input.Name == value.Name);
        }
    }
}
