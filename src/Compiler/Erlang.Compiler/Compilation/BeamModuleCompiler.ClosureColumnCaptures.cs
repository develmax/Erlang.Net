using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitLiteralClosureCases(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Arity < 2 || function.Arity >= FirstReservedXRegister
                || function.Clauses.Count < 2 || function.Clauses[^1].Patterns[0] is not Erlang.Pattern.Variable)
                return false;

            var rows = new List<(Term? Key, Expr.Fun Closure, Dictionary<string, int> Inputs)>();
            foreach (var row in function.Clauses)
            {
                if (row is not { Guard: null, Body: Expr.Fun { SelfName: null } closure }
                    || !IndependentVariables(row.Patterns.Skip(1)) || row.Patterns.Skip(1).Any(IsWildcard))
                    return false;

                var key = row.Patterns[0] as Erlang.Pattern.Literal;
                if (key is null && (!ReferenceEquals(row, function.Clauses[^1]) || !IndependentVariables(row.Patterns)))
                    return false;

                var inputs = new Dictionary<string, int>(StringComparer.Ordinal);
                for (int i = 0; i < row.Patterns.Count; i++)
                    if (row.Patterns[i] is Erlang.Pattern.Variable binding && !IsWildcard(binding))
                        inputs.Add(binding.Name, i);

                var captures = ClosureCaptures.Capture(closure, inputs.Keys.ToDictionary(name => name, _ => (Term)Nil.Value));
                if (captures.Count == 0 || captures.Count + closure.Clauses[0].Patterns.Count > BeamWire.MaximumArity)
                    return false;

                rows.Add((key?.Value, closure, inputs.Where(pair => captures.ContainsKey(pair.Key)).ToDictionary(pair => pair.Key, pair => pair.Value)));
            }

            foreach (var (key, closure, inputs) in rows)
            {
                int next = key is null ? 0 : Label();
                if (key is not null)
                {
                    owner.Op(ExactEqualTest, LabelTag, next);
                    owner.Operand(XRegisterTag, 0);
                    owner.LiteralOperand(key);
                }

                owner.EmitClosureAllocation(inputs.Count, inputs.Values.Max() + 1, 1);
                entryCaptureOrder = inputs;
                EmitGeneralClosure(closure, heapChecked: true, captureRegisters: inputs);
                owner.instructions.WriteByte(Return);
                if (next != 0)
                    Mark(next);
            }

            return true;
        }

        private bool TryEmitFieldCaptureTransfer(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Tuple fields], Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable callback, Value: Expr.Fun { SelfName: null } closure }, Expr.Call tail]
                        }
                    }]
                || !DistinctBindings(input, callback) || !IndependentVariables(fields.Items, input, callback)
                || !MatchesVariables(tail.Arguments, callback, input) || !TryResolveOrdinaryCallTarget(tail, out _))
                return false;

            var variablesInScope = fields.Items.Cast<Erlang.Pattern.Variable>().Append(input).Where(p => !IsWildcard(p));
            var available = variablesInScope.ToDictionary(p => p.Name, _ => (Term)Nil.Value, StringComparer.Ordinal);
            if (ClosureCaptures.Capture(closure, available).Keys.ToArray() is not [var capture] || capture == input.Name)
                return false;

            EmitTupleArityGuard(1, fields.Items.Count, failure);
            owner.EmitClosureAllocation(1, 2, 1);
            owner.EmitTuplePart(1, Array.FindIndex(fields.Items.ToArray(), p => ((Erlang.Pattern.Variable)p).Name == capture), 1);
            EmitGeneralClosure(
                closure,
                heapChecked: true,
                destination: 1,
                captureRegisters: new Dictionary<string, int> { [capture] = 1 }
            );
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitPreparedTail(tail, location);

            return true;
        }

        private bool TryEmitCapturedKeyedWrite(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not { SelfName: null, CaptureCount: 4, GuardFailure: null }
                || owner.receiveScratchRegisters is not null || function.IsInlineFailure || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable item, Erlang.Pattern.Variable store, Erlang.Pattern.Variable mode,
                        Erlang.Pattern.Variable a, Erlang.Pattern.Variable b], Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable key, Value: Expr.Call identify },
                            Expr.Match { Pattern: Erlang.Pattern.Variable value, Value: Expr.Call create },
                            Expr.Match
                            {
                                Pattern: Erlang.Pattern.Literal success, Value: Expr.Call
                                {
                                    Arguments: [
                                Expr.Variable target, Expr.Tuple tuple]
                                } write
                            } match, var result]
                        }
                }]
                || !DistinctBindings(
                    item,
                    store,
                    mode,
                    a,
                    b,
                    key,
                    value
                ) || !MatchesVariables(identify.Arguments, mode, item)
                || !MatchesVariables(
                    create.Arguments,
                    mode,
                    item,
                    a,
                    b
                ) || store.Name != target.Name || !MatchesVariables(tuple.Items, key, value)
                || !new[] { identify, create, write }.All(call => TryResolveOrdinaryCallTarget(call, out _))
                || !TryFoldSourceConstant(result, out var answer))
                return false;

            int invalid = Label();
            EmitFrameAllocation(5, 5);
            SaveOutgoingX(0, 0);
            for (int slot = 1; slot < 5; slot++)
                SaveOutgoingX(5 - slot, slot);

            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.MoveToX0(XRegisterTag, 2);
            var at = EmitBranchCall(identify, location);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(2, 2);
            ReloadOutgoingY(3, 4);
            SaveOutgoingX(0, 3);
            ReloadOutgoingY(1, 3);
            EmitRangeTrim(3, 2);
            owner.MoveToX0(XRegisterTag, 4);
            at = EmitBranchCall(create, at);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTagMatchTuple(1, (YRegisterTag, 0), (XRegisterTag, 0));
            ReloadOutgoingY(1, 0);
            EmitRangeTrim(2, 0);
            at = EmitBranchCall(write, at);
            owner.Op(ExactEqualTest, LabelTag, invalid);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(success.Value);
            owner.EmitConstant(answer, 0);
            owner.EmitFrameReturn(0);
            Mark(invalid);
            owner.EmitArithmeticLine(match.SourceLine, ref at);
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;
        }
    }
}
