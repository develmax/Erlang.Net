using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A default argument propagated from every entry site makes
        // a sole [] pattern irrefutable. Keep the test on open entries.
        private bool TryEmitClosedNilResult(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function)
                || function.Clauses is not [{ Guard: null, Body: Expr.Literal result } clause])
            {
                return false;
            }

            int input = -1;
            var names = new HashSet<string>(StringComparer.Ordinal);
            for (int index = 0; index < clause.Patterns.Count; index++)
            {
                var pattern = clause.Patterns[index];
                if (pattern is Erlang.Pattern.Variable variable && (IsWildcard(variable) || names.Add(variable.Name)))
                {
                    continue;
                }

                if (input >= 0 || !IsEmptyListPattern(pattern))
                {
                    return false;
                }

                input = index;
            }

            if (input < 0 || !HasOnlyLocalCalls(function, function.Arity, (_, call) => IsNilExpression(call.Arguments[input])))
            {
                return false;
            }

            owner.EmitLiteralReturn(result.Value);

            return true;
        }

        private bool TryEmitCommonLiteralColumn(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 2
                || function.Clauses is not [{ Patterns: [Erlang.Pattern.Literal { Value: Integer key }, _] }, _, .., var last]
                || last.Guard is not null || !HasUnconditionalParameters(last)
                || !TryFoldSourceConstant(last.Body, out var fallback))
            {
                return false;
            }

            var rows = new SortedDictionary<Atom, Term>(AtomDispatchOrder);
            var exits = new HashSet<Term> { fallback };
            foreach (var clause in function.Clauses.SkipLast(1))
            {
                if (clause is not { Guard: null, Patterns: [Erlang.Pattern.Literal first, Erlang.Pattern.Literal { Value: Atom tag }] }
                    || !key.Equals(first.Value) || !TryFoldSourceConstant(clause.Body, out var value)
                    || !rows.TryAdd(tag, value) || !exits.Add(value))
                {
                    return false;
                }
            }

            var arms = rows.Reverse().Select(pair => (pair.Key, pair.Value, Target: Label())).ToArray();
            int reject = Label();
            owner.Op(ExactEqualTest, LabelTag, reject);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(key);
            EmitAtomMatrixSelection(1, reject, arms.Reverse().Select(arm => (arm.Key, arm.Target)));
            foreach (var (_, value, target) in arms)
            {
                Mark(target);
                owner.EmitLiteralReturn(value);
            }

            Mark(reject);
            owner.EmitLiteralReturn(fallback);

            return true;
        }

        // When every call supplies the same module, the apply operands
        // disappear. The map check and exact update can still fail separately.
        private bool TryEmitClosedModuleMapTail(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity < 2 || function.Arity >= FirstReservedXRegister
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [.., Erlang.Pattern.Variable input, Erlang.Pattern.Variable source],
                    Body: Expr.Call
                    {
                        DynamicRemote: true, Arguments: [
                        Expr.Variable target, Expr.Literal { Value: Atom member }, Expr.List
                        {
                            Tail: null, Items: [..,
                            Expr.Map
                            {
                                Base: Expr.Variable original, Fields: [
                                { Key: Expr.Literal key, Exact: true, Value: Expr.Variable value }]
                            } map]
                        } args]
                    } dynamicCall
                } clause]
                || !HasUnconditionalParameters(clause) || target.Name != source.Name || original.Name != input.Name
                || value.Name != source.Name || args.Items.Count != function.Arity - 1
                || !MatchesVariables(args.Items.SkipLast(1).ToArray(), clause.Patterns.SkipLast(2).Cast<Erlang.Pattern.Variable>().ToArray()))
            {
                return false;
            }

            var module = ReadClosedForwardedAtom(function, function.Arity - 1);
            if (module is not null && (module.Name == ErlangModuleNames.Module || IsTrappingTailBif(module.Name, member.Name, args.Items.Count)))
            {
                return false;
            }

            int slot = args.Items.Count - 1;
            int badMap = Label();
            int live = module is null ? function.Arity : args.Items.Count;
            var at = new BeamSourceLocation(map.FailureSourceFile ?? location.File,
                map.FailureSourceLine > 0 ? map.FailureSourceLine : dynamicCall.SourceLine);
            EmitMapTypeTest(slot, badMap);
            owner.EmitLine(at);
            EmitMapInstruction(
                true,
                0,
                slot,
                live,
                1,
                destination: slot
            );
            owner.LiteralOperand(key.Value);
            if (module is null)
            {
                owner.Operand(XRegisterTag, args.Items.Count);
                EmitFrameAllocation(live, 0);
                owner.EmitConstant(member, live);
                owner.EmitCallLine(dynamicCall, at);
                owner.Op(TailDynamicApply, BeamWire.UnsignedTag, args.Items.Count);
                owner.Operand(BeamWire.UnsignedTag, 0);
            }
            else
            {
                owner.LiteralOperand(module);
                var remote = dynamicCall with { Module = module.Name, Function = member.Name, Arguments = args.Items, DynamicRemote = false };
                EmitPreparedTail(remote, at);
            }

            Mark(badMap);
            EmitIndexedBadMap(slot, null, at);

            return true;
        }
    }
}
