using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitObservedRecordScan(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Tuple row], Tail: Erlang.Pattern.Variable tail },
                            Erlang.Pattern.Variable state], Body: Expr.Sequence
                            {
                                Items: [var notify, Expr.Case { Value: Expr.Call { Arguments: [Expr.Variable first, Expr.Variable input] } check } choice]
                            }
                },
                { Guard: null, Patterns: [var nil, Erlang.Pattern.Variable], Body: Expr.Sequence { Items: [var finish, var result] } }]
                || !IsEmptyListPattern(nil) || ReadContextualEffect(finish) is not { } terminal || !TryFoldSourceConstant(result, out var done)
                || !ReadBooleanBranches(choice, out var yes, out var no) || !BooleanChain(check, []) || !TryResolveOrdinaryCallTarget(check, out _)
                || yes is not Expr.Call repeat || !MatchesVariables(repeat.Arguments, tail, state) || !TryResolveOrdinaryCallTarget(repeat, out _)
                || no is not Expr.Tuple { Items: [Expr.Literal error, Expr.Variable last] }
                || ReadEventRecord(row) is not { } record || !DistinctBindings(tail, state) || input.Name != state.Name
                || record.Fields.ContainsKey(tail.Name) || record.Fields.ContainsKey(state.Name)
                || !record.Fields.TryGetValue(first.Name, out int key) || !record.Fields.TryGetValue(last.Name, out int position)
                || key == position || row.Items[key] is not Erlang.Pattern.Variable a || row.Items[position] is not Erlang.Pattern.Variable b
                || ReadContextualEffect(notify, a, b) is not { } observe)
                return false;

            int empty = Label();
            int reject = Label();
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                3
            );
            EmitDetailRecordTest(
                2,
                record.Count,
                record.Tag,
                failure
            );
            EmitFrameAllocation(4, 4, observe.Words);
            SaveOutgoingX(3, 2);
            SaveOutgoingX(1, 3);
            SaveRequestField(2, key, 1);
            SaveRequestField(2, position, 0);
            PrepareContextualEffect(observe, (YRegisterTag, 1), (YRegisterTag, 0));
            var at = EmitBranchCall(observe.Call, location);
            ReloadOutgoingY(3, 1);
            ReloadOutgoingY(1, 0);
            ClearDetailSlots(1);
            at = EmitBranchCall(check, at);
            owner.Op(ExactEqualTest, LabelTag, reject);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(Term.A(ErlangBooleanAtoms.True));
            ReloadOutgoingY(3, 1);
            ReloadOutgoingY(2, 0);
            EmitProtectedProjectionTail(repeat, 4, at);
            Mark(reject);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(error.Value);
            owner.Operand(YRegisterTag, 0);
            owner.EmitFrameReturn(4);
            Mark(empty);
            EmitProjectionTest(IsNil, 0, failure);
            EmitFrameAllocation(0, 0);
            PrepareContextualEffect(terminal);
            EmitBranchCall(terminal.Call, location);
            owner.EmitConstant(done, 0);
            owner.EmitFrameReturn(0);

            return true;
        }

        private bool TryEmitNestedProbeEffect(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [], Body: Expr.Case
                        {
                            Value: Expr.Call { Arguments: [Expr.Call { Arguments: [] } seed, var request, Expr.Literal flag, Expr.Literal mode] } fetch,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom envelope },
                            Erlang.Pattern.Variable ignored, Erlang.Pattern.List
                                    {
                                        Items: [Erlang.Pattern.Tuple
                                        {
                                            Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..]
                                        } record], Tail: null
                                    }]
                                }],
                                Body: Expr.Sequence { Items: [var notify, Expr.Call { Arguments: [Expr.Literal x, Expr.Literal y, Expr.Literal z] } tail] }
                            },
                            { Guard: null, Patterns: [Erlang.Pattern.Variable], Body: var fallback }]
                        }
                    }]
                || !TryFoldRequest(request, out var literal) || ReadContextualEffect(notify) is not { } effect
                || !new[] { seed, fetch, tail }.All(call => TryResolveOrdinaryCallTarget(call, out _))
                || !TryFoldSourceConstant(fallback, out var miss))
                return false;

            var checks = record.Items.Skip(1).OfType<Erlang.Pattern.Literal>().ToArray();
            if (checks.Length != 1 || !IndependentVariables(record.Items.Skip(1).Where(item => item is not Erlang.Pattern.Literal), ignored))
                return false;

            int skip = Label();
            EmitFrameAllocation(0, 0);
            var at = EmitBranchCall(seed, location);
            owner.EmitConstant(flag.Value, 2);
            owner.EmitConstant(mode.Value, 3);
            owner.EmitConstant(literal, 1);
            at = EmitBranchCall(fetch, at);
            EmitDetailRecordTest(
                0,
                3,
                envelope,
                skip
            );
            owner.EmitTuplePart(0, 2, 0);
            owner.EmitNonemptyList(0, skip);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            EmitDetailRecordTest(
                1,
                record.Items.Count,
                tag,
                skip
            );
            owner.EmitTuplePart(1, Array.FindIndex(record.Items.ToArray(), 1, item => item is Erlang.Pattern.Literal), 1);
            owner.Op(ExactEqualTest, LabelTag, skip);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(checks[0].Value);
            EmitProjectionTest(IsNil, 0, skip);
            PrepareContextualEffect(effect);
            at = EmitBranchCall(effect.Call, at);
            owner.EmitConstant(y.Value, 1);
            owner.EmitConstant(z.Value, 2);
            owner.EmitConstant(x.Value, 0);
            EmitProtectedProjectionTail(tail, 0, at);
            Mark(skip);
            owner.EmitConstant(miss, 0);
            owner.EmitFrameReturn(0);

            return true;

            static bool TryFoldRequest(Expr expression, out Term value)
            {
                if (expression is Expr.List { Tail: null, Items: [Expr.RecordConstruction { Wildcard: null } record] }
                    && TryFoldSourceConstant(RecordExpressions.Create(record), out var item))
                {
                    value = Term.List(item);

                    return true;
                }

                return TryFoldSourceConstant(expression, out value);
            }
        }
    }
}
