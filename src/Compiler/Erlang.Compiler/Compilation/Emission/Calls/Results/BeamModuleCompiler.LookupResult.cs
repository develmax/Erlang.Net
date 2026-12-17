using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitLookupResult(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is { SelfName: null, GuardFailure: null, CaptureCount: 0 } && function.Clauses is [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom tag },
                    Erlang.Pattern.Tuple inner, ..]
                    } outer, Erlang.Pattern.Variable tail],
                    Body: Expr.List { Items: [Expr.Variable value], Tail: Expr.Variable rest }
                }]
                && !IsWildcard(tail) && tail.Name == rest.Name && IndependentVariables(inner.Items.Concat(outer.Items.Skip(2)), tail)
                && inner.Items.Count >= 2 && inner.Items[0] is Erlang.Pattern.Variable field && !IsWildcard(field) && value.Name == field.Name)
            {
                owner.EmitRecordTest(
                    failure,
                    XRegisterTag,
                    0,
                    tag,
                    outer.Items.Count
                );
                owner.EmitTuplePart(0, 1, 2);
                EmitTupleArityGuard(2, inner.Items.Count, failure);
                EmitOwnedRecordHeap(ConsHeapWords, 3);
                owner.EmitTuplePart(2, 0, 0);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 0);
                owner.instructions.WriteByte(BeamEmissionFormat.Return);

                return true;
            }

            if (ReadLookupContext(function) is not { Sequence.Items.Count: 2 } context
                || ReadLookupTransaction(context) is not { } action || !IsContextCapture(context, action))
            {
                return false;
            }

            if (context.Inputs.Length == 1 && action.Decision.Clauses is [_,
                {
                    Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom ok }, Erlang.Pattern.Variable values] }],
                    Guard: null, Body: Expr.Tuple
                    {
                        Items: [Expr.Literal { Value: Atom result },
                        Expr.Call { Arguments: [Expr.Fun { SelfName: null } reducer, var seed, Expr.Variable items] } reduce]
                    }
                }]
                && !ok.Equals(action.Abort) && DistinctBindings([.. context.Bound, values]) && items.Name == values.Name
                && HasClosureInputs(reducer, [.. context.Bound, values])
                && AttributeLiteral.TryNormalizeConstant(seed, out var initial) && TryResolveOrdinaryCallTarget(reduce, out _))
            {
                EmitTupleLookupInputs(context, 0);
                var at = EmitBranchCall(context.Read, location);
                EmitTupleLookupClosure(action.Closure, context, new HashSet<string>());
                at = EmitBranchCall(action.Run, at);
                var labels = EmitLookupSelection(action, ok, 2);
                owner.EmitClosureAllocation(0, 3, 1);
                EmitGeneralClosure(reducer, heapChecked: true);
                owner.EmitConstant(initial, 1);
                EmitBranchCall(reduce, at);
                EmitTaggedRegisterResult(result);
                owner.EmitFrameReturn();
                EmitLookupAbort(action, labels, 0);

                return true;
            }

            return TryEmitLookupRecord(context, action);
        }

        private (int Abort, int Miss) EmitLookupSelection(LookupTransaction action, Atom tag, int payload)
        {
            int success = Label();
            int abort = Label();
            int miss = Label();
            EmitTupleArityGuard(0, 2, miss);
            EmitRegisterCaseTagSelection([(action.Abort, abort), (tag, success)], miss, payload);
            Mark(success);

            return (abort, miss);
        }

        private void EmitLookupAbort(LookupTransaction action, (int Abort, int Miss) labels, int slots)
        {
            Mark(labels.Abort);
            EmitOwnedRecordHeap(3, 3);
            EmitLookupTag(action.Error, 2);
            owner.EmitFrameReturn(slots);
            Mark(labels.Miss);
            EmitCaseEnd(CaseSourceLocation(action.Decision));
        }

        private bool TryEmitLookupRecord(LookupContext context, LookupTransaction action)
        {
            if (context.Inputs.Length != 2 || action.Decision.Clauses is not [_,
                {
                    Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom emptyTag }, var empty] }],
                    Guard: null, Body: var missing
                },
                {
                    Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom found },
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable row], Tail: null }]
                    }],
                    Guard: { } guard, Body: Expr.Tuple
                    {
                        Items: [Expr.Literal { Value: Atom result },
                            Expr.RecordUpdate { Value: Expr.Variable source, Fields: [{ Value: Expr.Variable key } change] } update]
                    }
                },
                { Patterns: [var any], Guard: null, Body: var other }]
                || !IsWildcard(any) || !IsEmptyListPattern(empty) || !DistinctBindings([.. context.Bound, row])
                || !emptyTag.Equals(found) || found.Equals(action.Abort)
                || !AttributeLiteral.TryNormalizeConstant(missing, out var fallback)
                || !AttributeLiteral.TryNormalizeConstant(other, out var alt) || !fallback.Equals(alt)
                || owner.ReadRecordTest(guard) is not { Value: Expr.Variable checkedRow, Name: var tag, Arity: var arity }
                || checkedRow.Name != row.Name || source.Name != row.Name || key.Name != context.Inputs[1].Name
                || update.Name != tag.Name || update.Arity != arity || arity >= RecordUpdateArityLimit
                || change.Index <= 0 || change.Index >= arity)
            {
                return false;
            }

            EmitTupleLookupInputs(context, 0);
            var at = EmitBranchCall(context.Read, location);
            EmitTupleLookupClosure(action.Closure, context, new HashSet<string>());
            EmitBranchCall(action.Run, at);
            var labels = EmitLookupSelection(action, found, 0);
            owner.EmitNonemptyList(0, labels.Miss);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.EmitRecordTest(
                labels.Miss,
                XRegisterTag,
                1,
                tag,
                arity
            );
            owner.EmitNilTest(XRegisterTag, 0, labels.Miss);
            EmitOwnedRecordHeap(arity + 4, 2);
            EmitOwnedRecordUpdate(
                arity,
                XRegisterTag,
                1,
                0,
                [(change.Index, YRegisterTag, 0, null)]
            );
            EmitLookupTag(result, 0);
            owner.EmitFrameReturn(1);
            Mark(labels.Abort);
            EmitTaggedRegisterResult(action.Error);
            owner.EmitFrameReturn(1);
            Mark(labels.Miss);
            owner.EmitConstant(fallback, 0);
            owner.EmitFrameReturn(1);

            return true;
        }
    }
}
