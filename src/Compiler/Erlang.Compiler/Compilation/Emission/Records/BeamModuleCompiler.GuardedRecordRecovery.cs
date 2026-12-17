using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Resolve literal apply through proper list spines without treating
        // arbitrary expressions in argument or tail position as constants.
        private Expr.Call? ResolveProperApply(Expr.Call call)
        {
            if (!IsApplyBif(call))
            {
                return call;
            }

            if (call.Arguments is not [
                Expr.Literal { Value: Atom module }, Expr.Literal { Value: Atom name }, var tail])
            {
                return null;
            }

            var values = new List<Expr>();
            while (tail is Expr.List cells)
            {
                values.AddRange(cells.Items);
                if (cells.Tail is null)
                {
                    return Direct();
                }

                tail = cells.Tail;
            }

            return IsNilExpression(tail) ? Direct() : null;

            Expr.Call? Direct() => values.Count <= BeamWire.MaximumArity
                ? call with { Module = module.Name, Function = name.Name, Arguments = values.ToArray() } : null;
        }

        private bool TryEmitGuardedRecordRecovery(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.Variable input, Erlang.Pattern.Tuple row, Erlang.Pattern.Variable expected, Erlang.Pattern.Variable fallback],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable link, Value: Expr.RecordAccess first },
                            Expr.Case
                        {
                            Value: Expr.Call { Arguments: [Expr.RecordAccess second] } project,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Variable required],
                                Body: Expr.Try
                                {
                                    After: null, Body: Expr.Call predicate,
                                    Clauses: [
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }],
                                        Body: Expr.Call
                                        {
                                            Arguments: [Expr.Tuple
                                            {
                                                Items: [
                                                        Expr.Literal tag, Expr.Variable found]
                                            }]
                                        } signal
                                    },
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }],
                                        Body: Expr.Variable negative
                                    }],
                                    Catches: [
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [var category, var reason, var stack] }],
                                        Body: Expr.Sequence { Items: [var observe, Expr.Variable missed] }
                                    }]
                                } attempt
                            },
                            { Guard: null, Patterns: [var other], Body: Expr.Variable unrelated }]
                        }]
                    }
                }]
                || !ReadOnlyField(row, out int field, out var record) || row.Items[field] is not Erlang.Pattern.Variable candidate
                || !DistinctBindings(
                    input,
                    candidate,
                    expected,
                    fallback,
                    link
                )
                || first.Value is not Expr.Variable start || start.Name != candidate.Name
                || second.Value is not Expr.Variable nested || nested.Name != link.Name
                || required.Name != expected.Name || !MatchesVariables(predicate.Arguments, input, candidate)
                || !IsEffectWildcard(category) || !IsEffectWildcard(reason) || !IsEffectWildcard(stack)
                || !IsEffectWildcard(other) || found.Name != candidate.Name || negative.Name != fallback.Name
                || missed.Name != fallback.Name || unrelated.Name != fallback.Name
                || !TryResolveOrdinaryCallTarget(project, out var module)
                || !TryResolveOrdinaryCallTarget(predicate, out var test)
                || !TryResolveOrdinaryCallTarget(signal, out var raise, allowControlTransfer: true)
                || (observe is Expr.Block block ? block.Body : observe) is not Expr.Case
                {
                    Value: Expr.Call allow
                } choice
                || !ReadBooleanBranches(choice, out var action, out var skip) || !TryFoldSourceConstant(skip, out _)
                || !TryResolveOrdinaryCallTarget(allow, out var check)
                || ReadConstantArguments(allow.Arguments) is not [var left, var right]
                || action is not Expr.Call call || ResolveProperApply(call) is not
                {
                    Arguments: [var firstArg, var secondArg, var thirdArg,
                        Expr.List { Items: [Expr.Variable context], Tail: null }]
                } invoke
                || context.Name != input.Name || !TryResolveOrdinaryCallTarget(invoke, out var target)
                || !TryFoldSourceConstant(firstArg, out var metadata)
                || !TryFoldSourceConstant(secondArg, out var kind) || !TryFoldSourceConstant(thirdArg, out var content))
            {
                return false;
            }

            int failure = owner.nextLabel - 2;
            int positive = Label();
            int handler = Label();
            int enabled = Label();
            int shared = Label();
            int invalid = Label();
            int unknown = Label();
            int inner = Label();
            int outer = Label();
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                1,
                record,
                row.Items.Count
            );
            owner.EmitTuplePart(1, field, 1);
            owner.EmitRecordTest(
                outer,
                XRegisterTag,
                1,
                Term.A(first.Name),
                first.Arity
            );
            owner.EmitTuplePart(1, first.Index, 4);
            owner.EmitRecordTest(
                inner,
                XRegisterTag,
                4,
                Term.A(second.Name),
                second.Arity
            );
            EmitFrameAllocation(5, 4);
            SaveOutgoingX(1, 0);
            SaveOutgoingX(3, 1);
            SaveOutgoingX(0, 2);
            SaveOutgoingX(2, 3);
            owner.EmitTuplePart(4, second.Index, 0);
            var at = EmitBranchCall(project with { Module = module }, location);
            owner.Op(ExactEqualTest, LabelTag, shared);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 3);

            // The equality operand dies before the try, leaving its slot for
            // the handler. A signal from the success branch must escape.
            owner.Op(TryEnter, YRegisterTag, 3);
            owner.Operand(LabelTag, handler);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(2, 0);
            var guarded = EmitBranchCall(predicate with { Module = test }, at);
            owner.Op(TryEnd, YRegisterTag, 3);
            EmitBooleanSelector(positive, shared, invalid);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(tag.Value);
            owner.Operand(YRegisterTag, 0);
            EmitPreparedFrameTail(new EntryCall(
                signal,
                raise,
                [],
                []
            ), guarded, 4);

            Mark(handler);
            owner.Op(TryCase, YRegisterTag, 3);
            owner.EmitConstant(right, 1);
            EmitFrameInitialization(3, 4, 0);
            owner.EmitConstant(left, 0);
            var checkedAt = EmitBranchCall(allow with { Module = check }, location);
            EmitBooleanSelector(enabled, shared, unknown);
            EmitOwnedRecordHeap(ConsHeapWords, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 2), null, 3);
            owner.EmitConstant(kind, 1);
            owner.EmitConstant(content, 2);
            EmitFrameInitialization(2, 3);
            owner.EmitConstant(metadata, 0);
            EmitBranchCall(invoke with { Module = target }, location);
            Mark(shared);
            ReloadOutgoingY(1, 0);
            owner.EmitFrameReturn(4);

            Mark(invalid);
            if (attempt.SourceLine != 0)
            {
                owner.EmitLine(new(attempt.PreprocessorFile ?? location.File, attempt.SourceLine));
            }

            owner.Op(TryCaseEnd, XRegisterTag, 0);
            EmitBooleanCaseFailure(unknown, CaseSourceLocation(choice) ?? checkedAt);
            BadField(inner, second, 4);
            BadField(outer, first, 1);

            return true;

            void BadField(int label, Expr.RecordAccess access, int source)
            {
                Mark(label);
                if (access.SourceLine != 0)
                {
                    owner.EmitLine(new(access.PreprocessorFile ?? location.File, access.SourceLine));
                }

                owner.Op(BadRecord, XRegisterTag, source);
            }
        }
    }
}
