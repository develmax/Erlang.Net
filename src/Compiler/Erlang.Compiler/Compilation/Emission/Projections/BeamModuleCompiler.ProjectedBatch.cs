using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProjectedBatch(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)))
                return false;

            if (recursiveClosure is { GuardFailure: null, SelfName: null, CaptureCount: var count } && count == function.Arity)
                return TryEmitRetiringCapture(function);

            return recursiveClosure is null && (TryEmitFieldBatch(function) || TryEmitEffectOnCallField(function));
        }

        private bool TryEmitRetiringCapture(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Variable dispose, Erlang.Pattern.Variable retained, Erlang.Pattern.Variable head, ..],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Call first,
                    Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: Expr.Call next },
                    Expr.Call last, Expr.Variable output]
                    }
                } row] || !HasUnconditionalParameters(row) || !MatchesVariables(first.Arguments, dispose)
                || !MatchesVariables(last.Arguments, retained) || result.Name != output.Name
                || !TryResolveOrdinaryCallTarget(first, out _) || !TryResolveOrdinaryCallTarget(next, out _)
                || !TryResolveOrdinaryCallTarget(last, out _))
                return false;

            var rest = row.Patterns.Skip(3).Cast<Erlang.Pattern.Variable>().Reverse().ToArray();
            if (!DistinctBindings([dispose, retained, head, result, .. rest]) || !MatchesVariables(next.Arguments, [head, retained, .. rest]))
                return false;

            int frame = function.Arity - 1;
            EmitFrameAllocation(function.Arity, frame);
            for (int i = function.Arity - 1; i > 0; i--)
                SaveOutgoingX(i, frame - i);

            var at = EmitBranchCall(first, location);
            for (int i = 0; i < rest.Length; i++)
                ReloadOutgoingY(i, i + 2);

            ReloadOutgoingY(frame - 1, 1);
            ReloadOutgoingY(frame - 2, 0);
            EmitRangeTrim(frame - 1, 1);
            at = EmitBranchCall(next, at);
            owner.Op(Swap, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            EmitBranchCall(last, at);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);

            return true;
        }

        private bool TryEmitEffectOnCallField(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b, Erlang.Pattern.Variable c, Erlang.Pattern.Variable d],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable intermediate, Value: Expr.Call first },
                    Expr.Match { Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable field, ..] } shape, Value: Expr.Call second } match,
                    .., Expr.Call { Arguments: [Expr.Variable target, Expr.Variable used, var args] } effect,
                    Expr.Variable result]
                    } sequence
                }]
                || !MatchesVariables(first.Arguments, c, d) || !MatchesVariables(second.Arguments, a, intermediate)
                || !TryResolveOrdinaryCallTarget(first, out _) || !TryResolveOrdinaryCallTarget(second, out _)
                || !TryResolveOrdinaryCallTarget(effect, out _) || !DistinctBindings(
                    a,
                    b,
                    c,
                    d,
                    intermediate,
                    field
                )
                || !IndependentVariables(
                    shape.Items.Skip(1),
                    a,
                    b,
                    c,
                    d,
                    intermediate,
                    field
                )
                || target.Name != b.Name || used.Name != field.Name || result.Name != field.Name)
                return false;

            var bound = shape.Items.OfType<Erlang.Pattern.Variable>().Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
            bound.UnionWith([a.Name, b.Name, c.Name, d.Name, intermediate.Name]);
            var constants = new Dictionary<string, Term>(StringComparer.Ordinal);
            foreach (var item in sequence.Items.Skip(2).SkipLast(2))
            {
                if (item is not Expr.Match { Pattern: Erlang.Pattern.Variable local, Value: var value }
                    || IsWildcard(local) || !bound.Add(local.Name) || !TryFoldSourceConstant(SubstituteConstants(value, constants), out var folded))
                    return false;

                constants.Add(local.Name, folded);
            }

            if (!TryFoldSourceConstant(SubstituteConstants(args, constants), out var options))
                return false;

            int bad = Label();
            EmitFrameAllocation(4, 2);
            SaveOutgoingX(1, 0);
            SaveOutgoingX(0, 1);
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                1
            );
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            var at = EmitBranchCall(first, location);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(1, 0);
            EmitFrameInitialization(1, 2);
            at = EmitBranchCall(second, at);
            EmitTupleArityGuard(0, shape.Items.Count, bad);
            SaveRequestField(0, 0, 1);
            ReloadOutgoingY(1, 1);
            owner.EmitConstant(options, 2);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 1);
            EmitBranchCall(effect, at);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);
            Mark(bad);
            owner.EmitLine(match.SourceLine == 0 ? at : new(match.PreprocessorFile, match.SourceLine));
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;
        }

        private bool TryEmitFieldBatch(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Literal { Value: Atom command }, Erlang.Pattern.Variable ignored, var input],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple row, Value: Expr.Call
                            {
                                DynamicRemote: true, Arguments: [Expr.Variable source, Expr.Literal { Value: Atom method },
                                Expr.List { Tail: null, Items: [] }]
                            } fetch
                        } match,
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable output, Value: Expr.Call
                            {
                                Arguments: [Expr.Fun { SelfName: null } callback]
                            } invoke
                        },
                        Expr.Tuple
                        {
                            Items: [.., Expr.RecordUpdate
                            {
                                Value: Expr.Variable basis, Fields: [
                                { Index: var first, Value: Expr.Variable edited }, { Index: var last, Value: Expr.Variable end }]
                            } update]
                        } reply]
                    }
                }, var other]
                || ReadLoggedStateFallback(other) is not { } fallback
                || ReadEventRecord(input) is not { Alias: { } whole } state || state.Count != update.Arity || state.Tag.Name != update.Name
                || whole.Name != basis.Name || !state.Fields.TryGetValue(source.Name, out int field)
                || first >= last || edited.Name != output.Name || row.Items.Count < 2
                || !IndependentVariables(row.Items) || !TryResolveOrdinaryCallTarget(invoke, out _))
                return false;

            var fields = state.Fields.Where(pair => pair.Key != source.Name).OrderBy(pair => pair.Value).ToArray();
            var variablesInRow = row.Items.Cast<Erlang.Pattern.Variable>().ToArray();
            var parameters = fields.Select(pair => new Erlang.Pattern.Variable(pair.Key)).ToArray();
            var scope = new List<Erlang.Pattern.Variable> { whole, new(source.Name) };
            if (!IsWildcard(ignored))
                scope.Add(ignored);

            scope.AddRange(parameters);
            scope.AddRange(variablesInRow);
            Erlang.Pattern.Variable[] captures = [.. parameters.Reverse(), .. variablesInRow.SkipLast(1).Reverse()];
            if (fields.Length == 0 || fields.Length + row.Items.Count >= FirstReservedXRegister
                || variablesInRow[^1].Name != end.Name || !DistinctBindings([.. scope, output])
                || !HasClosureInputs(callback, scope.ToArray(), captures))
                return false;

            var prefix = new List<Term>();
            foreach (var value in reply.Items.SkipLast(1))
            {
                if (!TryFoldSourceConstant(value, out var literal))
                    return false;

                prefix.Add(literal);
            }

            int fallbackLabel = Label();
            int bad = Label();
            owner.EmitAtomTest(0, command.Name, fallbackLabel);
            EmitDetailRecordTest(
                2,
                state.Count,
                state.Tag,
                fallbackLabel
            );
            EmitFrameAllocation(3, 2);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(2, 1);
            owner.EmitTuplePart(2, field, 0);
            owner.EmitConstant(method, 1);
            owner.EmitCallLine(fetch, location);
            var at = CallLocation(fetch, location);
            owner.Op(DynamicApply, BeamWire.UnsignedTag, 0);
            EmitTupleArityGuard(0, row.Items.Count, bad);
            owner.EmitClosureAllocation(captures.Length, 1, 1);
            var registers = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < variablesInRow.Length - 1; i++)
            {
                owner.EmitTuplePart(0, i, i + 1);
                registers.Add(variablesInRow[i].Name, i + 1);
            }

            SaveRequestField(0, variablesInRow.Length - 1, 0);
            for (int i = 0; i < fields.Length; i++)
            {
                int target = i == 0 ? 0 : variablesInRow.Length - 1 + i;
                owner.EmitTuplePart(
                    1,
                    fields[i].Value,
                    target,
                    YRegisterTag
                );
                registers.Add(fields[i].Key, target);
            }

            var previous = entryCaptureOrder;
            try
            {
                entryCaptureOrder = captures.Select((variable, i) => (variable.Name, i)).ToDictionary(p => p.Name, p => p.i);
                EmitGeneralClosure(callback, heapChecked: true, captureRegisters: registers);
            }
            finally
            {
                entryCaptureOrder = previous;
            }

            EmitBranchCall(invoke, at);
            owner.Op(TestHeap, BeamWire.UnsignedTag, state.Count + 1 + prefix.Count + 2);
            owner.Operand(BeamWire.UnsignedTag, 1);
            EmitStackRecordUpdate(
                state.Count,
                1,
                false,
                (first, XRegisterTag, 0, 0),
                (last, YRegisterTag, 0, 0)
            );
            owner.EmitTupleHeader(XRegisterTag, prefix.Count + 1);
            foreach (var item in prefix)
                owner.LiteralOperand(item);

            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(2);
            Mark(fallbackLabel);
            EmitLoggedStateFallback(fallback);
            Mark(bad);
            owner.EmitLine(match.SourceLine == 0 ? at : new(match.PreprocessorFile, match.SourceLine));
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;
        }
    }
}
