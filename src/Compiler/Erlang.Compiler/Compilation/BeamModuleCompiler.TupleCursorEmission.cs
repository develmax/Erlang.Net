using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProjectedTupleMapping(FunctionDefinition function)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled || recursiveClosure is not null
                || owner.receiveScratchRegisters is not null || function.Arity + 1 >= FirstReservedXRegister)
                return false;

            if (function.HasProvenRecursiveTupleInput && !function.IsRecursiveListMapper)
                return TryEmitProvenTupleContinuation(function) || TryEmitTupleCursorSource(function);

            if (!function.IsRecursiveListMapper)
                return TryEmitTupleCursorEffect(function);

            if (function.Arity < 3 || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable item], Tail: Erlang.Pattern.Variable tail }, ..],
                    Body: Expr.List
                    {
                        Items: [Expr.Tuple { Items: [Expr.Call transform, Expr.Variable copy] }],
                        Tail: Expr.Call { Module: null, DynamicRemote: false } again
                    }
                } row,
                { Guard: null, Patterns: [Erlang.Pattern.Variable exhausted, ..], Body: Expr.Variable terminal }]
                || !IndependentVariables(row.Patterns.Skip(1), item, tail)
                || !TryResolveOrdinaryCallTarget(transform, out _) || exhausted.Name != terminal.Name
                || copy.Name != item.Name || again.Function != function.Name
                || !entries.TryGetValue((function.Name, function.Arity), out int entry))
                return false;

            var captures = row.Patterns.Skip(1).Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings([item, tail, .. captures]) || !MatchesVariables(again.Arguments, [tail, .. captures])
                || !MatchesVariables(transform.Arguments, [captures[^1], .. captures.SkipLast(1), item]))
                return false;

            // X1 through X(n-1) keep their incoming positions. The input
            // cell and mapped value both survive the recursive call.
            int count = captures.Length;
            int frame = count + 2;
            int empty = Label();
            owner.EmitNonemptyList(0, empty);
            EmitFrameAllocation(function.Arity, frame);
            for (int register = count; register > 0; register--)
                SaveOutgoingX(register, frame - register);

            owner.EmitListParts(
                0,
                YRegisterTag,
                1,
                YRegisterTag,
                0
            );
            owner.MoveToX0(XRegisterTag, count);
            ReloadOutgoingY(1, count);
            var at = EmitBranchCall(transform, location);
            ReloadOutgoingY(0, function.Arity);
            for (int register = 1; register <= count; register++)
            {
                ReloadOutgoingY(frame - register, register);
                if (register == 1)
                    SaveOutgoingX(0, frame - 1);
            }

            owner.MoveRegister(
                YRegisterTag,
                1,
                YRegisterTag,
                frame - 2
            );
            EmitRangeTrim(count, 2);
            owner.MoveToX0(XRegisterTag, function.Arity);
            if (at != location)
                owner.EmitLine(location);

            owner.EmitFieldCall(function.Arity, entry);
            EmitOwnedRecordHeap(5, 1);
            owner.EmitTagMatchTuple(1, (YRegisterTag, 1), (YRegisterTag, 0));
            EmitDigitCons(XRegisterTag, 1);
            owner.EmitFrameReturn(2);
            Mark(empty);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitTupleCursorSource(FunctionDefinition function)
        {
            if (function.Clauses[0] is not
                {
                    Guard: null, Patterns: [
                    Erlang.Pattern.List { Items: [Erlang.Pattern.Tuple tuple], Tail: Erlang.Pattern.Variable rest }, ..],
                    Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Call source, ..] } nested
                } row
                || !IndependentVariables(tuple.Items.Concat(row.Patterns.Skip(1)), rest)
                || !TryResolveOrdinaryCallTarget(source, out _) || source.Arguments.Count >= FirstReservedXRegister
                || !entries.ContainsKey((nested.Function, nested.Arguments.Count)))
                return false;

            var values = new List<Term>();
            foreach (var argument in source.Arguments)
            {
                if (!TryFoldSourceConstant(argument, out var literal))
                    return false;

                values.Add(literal);
            }

            var fields = tuple.Items.Cast<Erlang.Pattern.Variable>().ToArray();
            var captures = row.Patterns.Skip(1).Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings([rest, .. fields, .. captures]))
                return false;

            var positions = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 1; i < nested.Arguments.Count; i++)
            {
                if (nested.Arguments[i] is not Expr.Variable input || !positions.TryAdd(input.Name, i))
                    return false;
            }

            if (positions.Count != fields.Length + function.Arity || !positions.ContainsKey(rest.Name)
                || fields.Concat(captures).Any(variable => !positions.ContainsKey(variable.Name)))
                return false;

            int frame = function.Arity + 1;
            int empty = Label();
            owner.EmitNonemptyList(0, empty);
            EmitFrameAllocation(function.Arity, frame);
            for (int i = captures.Length; i > 0; i--)
                SaveOutgoingX(i, frame - i);

            owner.EmitListParts(
                0,
                YRegisterTag,
                1,
                YRegisterTag,
                0
            );
            for (int i = values.Count - 1; i >= 0; i--)
                owner.EmitConstant(values[i], i);

            var at = EmitBranchCall(source, location);
            for (int i = 0; i < fields.Length; i++)
                owner.EmitTuplePart(
                    1,
                    i,
                    positions[fields[i].Name],
                    YRegisterTag
                );

            ReloadOutgoingY(0, positions[rest.Name]);
            for (int i = 0; i < captures.Length; i++)
                ReloadOutgoingY(frame - i - 1, positions[captures[i].Name]);

            EmitProtectedProjectionTail(nested, frame, at);
            Mark(empty);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitTupleCursorEffect(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable item], Tail: Erlang.Pattern.Variable rest }, ..],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Call
                        {
                            Arguments: [.., Expr.Binary
                            {
                                Operator: ErlangOperators.Append, Left: Expr.Variable prefix,
                                Right: var suffix
                            } append]
                        } effect,
                        Expr.Call { Module: null, DynamicRemote: false } again]
                    }
                } row,
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items.Count: 0, Tail: null }, ..],
                    Body: Expr.Call { Module: null, DynamicRemote: false } resume
                } end,
                { Guard: null, Body: Expr.Call { IsListGeneratorSourceFailure: true } bad }]
                || again.Function != function.Name || !TryResolveOrdinaryCallTarget(effect, out _)
                || !entries.ContainsKey((resume.Function, resume.Arguments.Count))
                || !entries.ContainsKey((function.Name, function.Arity))
                || effect.Arguments.Count >= FirstReservedXRegister || resume.Arguments.Count < 1
                || !IndependentVariables(row.Patterns.Skip(1), item, rest) || !IndependentVariables(end.Patterns.Skip(1)))
                return false;

            int frame = function.Arity;
            var captures = row.Patterns.Skip(1).Cast<Erlang.Pattern.Variable>().ToArray();
            var resumeNames = end.Patterns.Skip(1).Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings([item, rest, .. captures]) || !DistinctBindings(resumeNames)
                || !MatchesVariables(again.Arguments, [rest, .. captures]))
                return false;

            int Index(Expr arg, Erlang.Pattern.Variable[] from) =>
                arg is Expr.Variable variable ? Array.FindIndex(from, v => v.Name == variable.Name) + 1 : 0;
            var prepared = effect.Arguments.SkipLast(1).Select(arg => Index(arg, captures)).ToArray();
            var returned = resume.Arguments.Select(arg => Index(arg, resumeNames)).ToArray();
            int prefixInput = Index(prefix, captures);
            var operations = new List<ListMapperCall>();
            if (prepared.Contains(0) || returned.Contains(0) || prefixInput == 0
                || !AppendListMapperCalls(
                    suffix,
                    item.Name,
                    operations,
                    allowAppend: true
                )
                || operations.Any(stage => stage.Call.Module is null && !entries.ContainsKey((stage.Call.Function, stage.Arguments.Length))
                    && owner.ResolveExternalModule(stage.Call.Function, stage.Arguments.Length) is null))
                return false;

            int empty = Label();
            int invalid = Label();
            owner.EmitNonemptyList(0, empty);
            EmitFrameAllocation(frame, frame);
            for (int i = frame - 1; i > 0; i--)
                SaveOutgoingX(i, frame - i);

            owner.EmitListParts(
                0,
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            var at = EmitListMapperCalls(operations, location);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(frame - prefixInput, 0);
            owner.EmitArithmeticLine(append.SourceLine, ref at);
            EmitAppend();
            for (int i = 1; i < prepared.Length; i++)
                ReloadOutgoingY(frame - prepared[i], i);

            if (prepared.Length != 0)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    prepared.Length
                );
                ReloadOutgoingY(frame - prepared[0], 0);
            }

            at = EmitBranchCall(effect, at);
            for (int i = frame - 1; i > 0; i--)
                ReloadOutgoingY(frame - i, i);

            ReloadOutgoingY(0, 0);
            EmitProtectedProjectionTail(again, frame, at);
            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 0, invalid);
            owner.EmitOrderedTailMoves(returned.Select((input, target) => (target, input)).Where(move => move.target != move.input).ToList(), []);
            EmitPreparedTail(resume, location);
            Mark(invalid);
            owner.EmitListMappingError(
                1,
                0,
                ComprehensionErrorReasons.BadGenerator,
                CallLocation(bad, location)
            );

            return true;
        }
    }
}
