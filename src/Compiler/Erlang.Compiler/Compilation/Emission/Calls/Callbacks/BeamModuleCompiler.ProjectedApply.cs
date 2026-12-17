using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record TaggedLanding(
            Expr Body,
            Atom Class,
            Atom Reason,
            int Width,
            Term Result
        );

        private TaggedLanding? ReadTaggedLanding(Expr expression, params Erlang.Pattern.Variable[] inputs)
        {
            if (expression is not Expr.Try
                {
                    Body: var body, After: null,
                    Clauses: [{ Guard: null, Patterns: [Erlang.Pattern.Variable value], Body: Expr.Variable returned }],
                    Catches: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                        Erlang.Pattern.Literal { Value: Atom code }, var reason, var trace]
                        }], Body: var fallback
                    }]
                }
                || !DistinctBindings([.. inputs, value]) || value.Name != returned.Name || !IsWildcard(trace)
                || ReadEventRecord(reason) is not { Alias: null, Fields.Count: 0 } detail
                || !TryFoldSourceConstant(fallback, out var constant))
            {
                return null;
            }

            return new(
                body,
                code,
                detail.Tag,
                detail.Count,
                constant
            );
        }

        private sealed record ProtectedMapping(
            TaggedLanding Landing,
            Expr.Fun Closure,
            Expr.Call Input,
            Expr.Call Map,
            Expr.Call Finish
        );

        private ProtectedMapping? ReadProtectedMapping(FunctionDefinition function)
        {
            if (function.Clauses is not [{ Guard: null, Patterns: [], Body: var body }]
                || ReadTaggedLanding(body) is not
                {
                    Body: Expr.Call
                    {
                        Arguments: [
                    Expr.Call { Arguments: [Expr.Fun { SelfName: null } closure, Expr.Call { Arguments: [] } input] } map]
                    } finish
                } landing
                || !TryResolveOrdinaryCallTarget(input, out _) || !TryResolveOrdinaryCallTarget(map, out _)
                || !TryResolveOrdinaryCallTarget(finish, out _) || owner.IsDeclaredNative((function.Name, 0)))
            {
                return null;
            }

            return new(
                landing,
                closure,
                input,
                map,
                finish
            );
        }

        private bool TryEmitTaggedLanding(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts())
            {
                return false;
            }
            if (function.Clauses is [
                {
                    Guard: null, Patterns: [
                    Erlang.Pattern.Variable receiver, Erlang.Pattern.Variable method, Erlang.Pattern.Variable argument], Body: var expression
                }]
                && ReadTaggedLanding(
                    expression,
                    receiver,
                    method,
                    argument
                ) is { Body: Expr.Call call } entry
                && ReadFixedApply(call) is { Module: Expr.Variable m, Function: Expr.Variable f, Arguments: [Expr.Variable x] }
                && m.Name == receiver.Name && f.Name == method.Name && x.Name == argument.Name)
            {
                int failure = Label();
                EmitFrameAllocation(3, 1);
                owner.Op(TryEnter, YRegisterTag, 0);
                owner.Operand(LabelTag, failure);
                owner.Op(Swap, XRegisterTag, 1);
                owner.Operand(XRegisterTag, 2);
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                EmitPreparedApply(
                    call,
                    1,
                    null,
                    location
                );
                owner.Op(TryEnd, YRegisterTag, 0);
                owner.EmitFrameReturn(1);
                EmitConstantCatchLanding(
                    failure,
                    entry.Class,
                    entry.Result,
                    fail => owner.EmitRecordTest(
                        fail,
                        XRegisterTag,
                        1,
                        entry.Reason,
                        entry.Width
                    )
                );

                return true;
            }
            if (ReadProtectedMapping(function) is not { } plan)
            {
                return false;
            }
            int handler = Label();
            int propagate = Label();
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 2);
            owner.EmitClosureHeap(0, 0, 1);
            EmitFrameInitialization(0, 1);
            EmitGeneralClosure(plan.Closure, heapChecked: true, destinationTag: YRegisterTag);
            owner.Op(TryEnter, YRegisterTag, 1);
            owner.Operand(LabelTag, handler);
            var at = EmitBranchCall(plan.Input, location);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            owner.EmitSlotKills([0]);
            at = EmitBranchCall(plan.Map, at);
            EmitBranchCall(plan.Finish, at);
            owner.Op(TryEnd, YRegisterTag, 1);
            owner.EmitFrameReturn(2);
            Mark(handler);
            owner.Op(TryCase, YRegisterTag, 1);
            owner.EmitAtomTest(
                0,
                plan.Landing.Class.Name,
                propagate,
                AtomTypeBits
            );
            owner.EmitRecordTest(
                propagate,
                XRegisterTag,
                1,
                plan.Landing.Reason,
                plan.Landing.Width
            );
            owner.EmitConstant(plan.Landing.Result, 0);
            owner.EmitFrameReturn(2);
            EmitPropagatedCatch(propagate);

            return true;
        }

        private bool TryEmitMappedExit(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Guard: null, Patterns: [], Body: Expr.Case
                    {
                        Value: Expr.Call { Module: null, Arguments: [] } input, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                            Erlang.Pattern.Literal a, Erlang.Pattern.Literal b]
                            }], Body: var returned
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Variable values], Body: Expr.Sequence
                            {
                                Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable mapper, Value: Expr.Fun { SelfName: null } closure },
                            Expr.Call { Arguments: [Expr.Call { Arguments: [Expr.Variable transform, Expr.Variable data] } map] } finish]
                            }
                        }]
                    }
                }]
                || !DistinctBindings(values, mapper) || transform.Name != mapper.Name || values.Name != data.Name
                || !TryFoldSourceConstant(returned, out var literal) || !Term.Tuple(a.Value, b.Value).Equals(literal)
                || !TryResolveOrdinaryCallTarget(input, out _) || !TryResolveOrdinaryCallTarget(map, out _)
                || !TryResolveOrdinaryCallTarget(finish, out _) || !localFunctions.TryGetValue((input.Function, 0), out var source)
                || ReadProtectedMapping(source) is not { Finish: { Module: "lists", Function: "flatten" } } plan
                || !plan.Landing.Result.Equals(literal)
                || ClosureCaptures.Capture(closure, new Dictionary<string, Term> { [values.Name] = Nil.Value }).Count != 0)
            {
                return false;
            }

            int action = Label();
            EmitFrameAllocation(0, 0);
            var at = EmitBranchCall(input, location);
            owner.Op(ExactEqualTest, LabelTag, action);
            owner.EmitTypedRegister(0, TupleTypeBits | ProperListTypeBits);
            owner.LiteralOperand(literal);
            owner.EmitFrameReturn(0);
            Mark(action);
            owner.EmitClosureAllocation(0, 1, 1);
            EmitGeneralClosure(closure, heapChecked: true, destination: 1);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            at = EmitBranchCall(map, at);
            EmitRetiredBranch(finish, 0, at);

            return true;
        }

        private bool TryEmitRemoteRelay(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not (null or { SelfName: null, GuardFailure: null, CaptureCount: 0 }) || !CanUseEntryTypeFacts())
            {
                return false;
            }
            var comparer = Comparer<Atom>.Create(CompareAtoms);
            if (function.Clauses is [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable module, Erlang.Pattern.Variable input,
                        Erlang.Pattern.Literal { Value: Atom direct }], Body: Expr.Call apply
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable candidate, Erlang.Pattern.Variable value,
                        Erlang.Pattern.Literal { Value: Atom indirect }], Body: Expr.Call
                        {
                            Arguments: [
                            Expr.Variable passed, Expr.Literal selected, Expr.Variable argument]
                        } relay
                }]
                && !direct.Equals(indirect) && DistinctBindings(module, input) && DistinctBindings(candidate, value)
                && ReadFixedApply(apply) is (Expr.Variable receiver, Expr.Literal { Value: Atom method }, [Expr.Variable item])
                && receiver.Name == module.Name && item.Name == input.Name && passed.Name == candidate.Name && argument.Name == value.Name
                && TryResolveOrdinaryCallTarget(relay, out _))
            {
                int remote = Label();
                int local = Label();
                owner.EmitMembershipSelect(2, failure, new[] { direct, indirect }.OrderBy(key => key, comparer)
                    .Select(key => ((Term)key, key.Equals(direct) ? remote : local)));
                Mark(remote);
                EmitFrameAllocation(2, 0);
                owner.EmitConstant(method, 2);
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                EmitPreparedApply(
                    apply,
                    1,
                    0,
                    location
                );
                Mark(local);
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    2
                );
                owner.EmitConstant(selected.Value, 1);
                EmitPreparedTail(relay, location);

                return true;
            }
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Variable source,
                        Erlang.Pattern.Variable data]
                    }], Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable target, Value: Expr.Case { Value: Expr.Call invocation } choice },
                            Expr.Tuple { Items: [Expr.Variable first, Expr.Variable second, Expr.Variable result] }]
                    }
                }]
                || !DistinctBindings(source, data, target) || first.Name != source.Name || second.Name != data.Name || result.Name != target.Name
                || ReadFixedApply(invocation) is not (Expr.Variable origin, Expr.Literal { Value: Atom member }, [Expr.Variable request])
                || origin.Name != source.Name || request.Name != data.Name || choice.Clauses.Count < 2)
            {
                return false;
            }
            var keys = new HashSet<Atom>();
            foreach (var clause in choice.Clauses)
            {
                if (clause is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                        Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable inner]
                        }], Body: Expr.Variable returned
                    }
                    || !DistinctBindings(source, data, inner) || inner.Name != returned.Name || !keys.Add(tag))
                {
                    return false;
                }
            }
            int join = Label();
            int invalid = Label();
            owner.EmitTupleCheck(0, 2, failure);
            EmitFrameAllocation(1, 2);
            EmitSavedTupleField(
                XRegisterTag,
                0,
                0,
                1
            );
            EmitSavedTupleField(
                XRegisterTag,
                0,
                1,
                0
            );
            ReloadOutgoingY(1, 1);
            owner.EmitConstant(member, 2);
            ReloadOutgoingY(0, 0);
            var at = EmitPreparedApply(
                invocation,
                1,
                null,
                location
            );
            owner.EmitTupleCheck(0, 2, invalid);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitMembershipSelect(1, invalid, keys.OrderBy(key => key, comparer).Select(key => ((Term)key, join)));
            Mark(join);
            EmitOwnedRecordHeap(4, 1);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(2);
            var originLine = CaseSourceLocation(choice);
            EmitBooleanCaseFailure(invalid, originLine == at ? null : originLine);

            return true;
        }
    }
}
