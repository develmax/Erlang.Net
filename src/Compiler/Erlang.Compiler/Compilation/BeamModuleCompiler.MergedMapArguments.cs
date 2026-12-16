using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // In a right-associated append chain the producers still execute
        // from left to right. Reuse the slot of the next argument for each
        // pending left operand, then pop one slot per append.
        private bool TryEmitProjectedMapChain(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [MapPattern shape],
                    Body: Expr.Binary { Operator: ErlangOperators.Append, Left: var prefix, Right: var expression }
                },
                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }], Body: var chosen },
                { Guard: null, Patterns: [Erlang.Pattern.Variable], Body: var other }]
                || ReadAtomMapFields(shape) is not { Length: >= 2 } fields || fields.Length >= FirstReservedXRegister
                || !DistinctBindings(fields.Select(field => field.Variable).ToArray()) || !TryFoldSourceConstant(prefix, out var start)
                || start is not Cons { Tail: Nil } lead || !TryFoldSourceConstant(chosen, out var yes) || !TryFoldSourceConstant(other, out var no))
                return false;

            int count = fields.Length;
            var calls = new List<Expr.Call>();
            var lines = new Stack<int>();
            while (expression is Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.Call call } append)
            {
                calls.Add(call);
                lines.Push(append.SourceLine);
                expression = append.Right;
            }

            if (expression is not Expr.Call last || calls.Count != count - 1)
                return false;

            calls.Add(last);
            var regs = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < calls.Count; i++)
            {
                if (calls[i].Arguments is not [Expr.Variable source] || !TryResolveOrdinaryCallTarget(calls[i], out _)
                    || !regs.TryAdd(source.Name, i == 0 ? 0 : count - i))
                    return false;
            }

            if (!fields.All(pair => regs.ContainsKey(pair.Variable.Name)))
                return false;

            int test = Label();
            int fallback = Label();
            EmitMapTypeTest(0, test);
            EmitKnownMapFields(
                XRegisterTag,
                0,
                fallback,
                fields.Select(pair => (pair.Key, XRegisterTag, regs[pair.Variable.Name])).ToArray()
            );
            EmitFrameAllocation(count, count - 1);
            for (int i = 1; i < count; i++)
                SaveOutgoingX(i, i - 1);

            var at = EmitBranchCall(calls[0], location);
            for (int i = 1; i < count; i++)
            {
                owner.Op(Swap, YRegisterTag, count - i - 1);
                owner.Operand(XRegisterTag, 0);
                at = EmitBranchCall(calls[i], at);
            }

            while (lines.TryPop(out int line))
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(0, 0);
                EmitRangeTrim(1, lines.Count);
                owner.EmitArithmeticLine(line, ref at);
                EmitAppend();
            }

            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.LiteralOperand(lead.Head), 0, 0);
            owner.EmitFrameReturn(0);
            Mark(test);
            owner.EmitAtomTest(0, key.Name, fallback);
            owner.EmitLiteralReturn(yes);
            Mark(fallback);
            owner.EmitLiteralReturn(no);

            return true;
        }

        private bool TryEmitMergedMapArguments(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || !owner.CoreMapCallsEnabled || function.Clauses is not [
                    {
                        Guard: null, Patterns: [
                    Erlang.Pattern.Variable input, Erlang.Pattern.Variable options], Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable baseMap, Value: var defaults },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable merged, Value: Expr.Call
                            {
                                DynamicRemote: false,
                                Module: MapModuleNames.Module, Function: MapModuleNames.Merge
                            } combine
                        },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable prepared, Value: Expr.Case
                            {
                                Value: Expr.Variable source, Clauses: [
                                {
                                    Guard: null, Patterns: [MapPattern
                                    {
                                        Fields: [
                                        {
                                            Key: Expr.Literal { Value: Atom key },
                                            Value: Erlang.Pattern.Literal omitted
                                        }]
                                    }], Body: var none
                                },
                                {
                                    Guard: null, Patterns: [MapPattern
                                    {
                                        Fields: [
                                            {
                                                Key: Expr.Literal same,
                                                Value: Erlang.Pattern.Variable field
                                            }]
                                    }], Body: Expr.List
                                    {
                                        Tail: null, Items: [
                                        Expr.Tuple { Items: [Expr.Literal marker, Expr.Variable selected] }]
                                    }
                                }]
                            } choice
                        },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Variable left,
                            Erlang.Pattern.Variable right]
                            }, Value: Expr.Call project
                        },
                        Expr.Call tail]
                    }
                    }]
                || !DistinctBindings(
                    input,
                    options,
                    baseMap,
                    merged,
                    prepared,
                    field,
                    left,
                    right
                )
                || !TryFoldSourceConstant(defaults, out var seed) || seed is not MapTerm
                || !MatchesVariables(combine.Arguments, baseMap, options) || source.Name != merged.Name
                || !same.Value.Equals(key) || !TryFoldSourceConstant(none, out var empty) || selected.Name != field.Name
                || !MatchesVariables(project.Arguments, input, merged) || !HasOrdinaryClosedTryTarget(project)
                || !HasFixedTupleCallResult(project, 2) || !MatchesVariables(
                    tail.Arguments,
                    left,
                    right,
                    prepared
                )
                || !TryResolveOrdinaryCallTarget(tail, out _))
                return false;

            int missing = Label();
            int add = Label();
            int join = Label();
            EmitFrameAllocation(2, 2);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(0, 1);
            owner.EmitConstant(seed, 0);
            var at = EmitBranchCall(combine, location);
            EmitKnownMapFields(
                XRegisterTag,
                0,
                missing,
                (key, XRegisterTag, 1)
            );
            owner.Op(ExactEqualTest, LabelTag, add);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(omitted.Value);
            owner.EmitConstant(empty, 0, YRegisterTag);
            owner.Op(Jump, LabelTag, join);
            Mark(add);
            EmitOwnedRecordHeap(3 + ConsHeapWords, 2);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(marker.Value);
            owner.Operand(XRegisterTag, 1);
            EmitWindowSingleton(XRegisterTag, 1, 1);
            SaveOutgoingX(1, 0);
            Mark(join);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(1, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 1);
            at = EmitBranchCall(project, at);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            ReloadOutgoingY(0, 2);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitProtectedProjectionTail(tail, 1, at);
            EmitBooleanCaseFailure(missing, CaseSourceLocation(choice));

            return true;
        }
    }
}
