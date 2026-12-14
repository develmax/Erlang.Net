using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record CursorReferenceArm(
            Expr.FunctionReference Reference,
            int Entry,
            Expr.Call Invoke,
            Expr.Call? Cleanup
        );

        // Binary guard failure must leave both original arguments intact.
        // Make references only on the selected edge. The optional cleanup
        // runs on normal return and preserves the original result.
        private bool TryEmitCursorReferenceFold(FunctionDefinition function)
        {
            if (function.Arity != 2 || !CanEmitCursorOwner(function) || function.Clauses.Count < 5
                || function.Clauses is not [
                    ..,
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable emptyState, var empty],
                    Body: Expr.Call { Arguments: [Expr.Variable baseState, var seed] } restart
                },
                {
                    Guard: var test, Patterns: [Erlang.Pattern.Variable singleState,
                            Erlang.Pattern.List { Items: [Erlang.Pattern.Variable item], Tail: null }],
                    Body: Expr.Call single
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable state, Erlang.Pattern.Variable data],
                    Body: Expr.Case { Value: Expr.Call read, Clauses: [var wide, var narrow] } choice
                }]
                || IsWildcard(emptyState) || emptyState.Name != baseState.Name || !IsEmptyListPattern(empty)
                || !TryFoldSourceConstant(seed, out var initial) || !IsOpaqueLocalEdge(restart) || restart.Function != function.Name
                || !DistinctBindings(singleState, item) || !IsUnaryBif(test, AutoImportNames.IsBinary, item)
                || !MatchesVariables(single.Arguments, singleState, item) || !IsOpaqueLocalEdge(single) || single.Function != function.Name
                || !DistinctBindings(state, data) || !MatchesVariables(read.Arguments, state, data) || !IsOpaqueLocalEdge(read)
                || ReadPayloadStep(
                    function,
                    wide,
                    [state, data],
                    true
                ) is not { } triple
                || ReadPayloadStep(
                    function,
                    narrow,
                    [state, data],
                    false
                ) is not { } pair || !pair.Result.Equals(triple.Result))
            {
                return false;
            }

            var arms = new SortedDictionary<Atom, CursorReferenceArm>(AtomDispatchOrder);
            foreach (var clause in function.Clauses.SkipLast(3))
            {
                if (clause.Patterns is not [var pattern, Erlang.Pattern.Variable input]
                    || !IsUnaryBif(clause.Guard, AutoImportNames.IsBinary, input)
                    || ReadEventRecord(pattern) is not { Count: 2 } record || IsWildcard(input)
                    || record.Fields.ContainsKey(input.Name) || record.Alias?.Name == input.Name)
                {
                    return false;
                }

                Expr body = clause.Body;
                Expr.Call? cleanup = null;
                if (body is Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: var operation },
                            Expr.Call after, Expr.Variable returned]
                    })
                {
                    if (record.Alias is not { } saved || !DistinctBindings(input, saved, result)
                        || result.Name != returned.Name || record.Fields.ContainsKey(result.Name)
                        || !MatchesVariables(after.Arguments, saved) || !BindColumnCall(ref after))
                    {
                        return false;
                    }

                    cleanup = after;
                    body = operation;
                }

                if (body is not Expr.Call
                    {
                        Arguments: [Expr.FunctionReference { Arity: 3 } reference, Expr.Variable resource, Expr.Variable value]
                    } invoke
                    || !record.Fields.ContainsKey(resource.Name) || input.Name != value.Name
                    || !entries.TryGetValue((reference.Name, reference.Arity), out int entry)
                    || !HasOrdinaryClosedTryTarget(invoke)
                    || ReadPayloadCallback(localFunctions[(invoke.Function, 3)]) is not { } producer
                    || !producer.Fold.Pair.Result.Equals(pair.Result)
                    || !arms.TryAdd(record.Tag, new(
                        reference,
                        entry,
                        invoke,
                        cleanup
                    )))
                {
                    return false;
                }
            }

            int checkList = Label();
            int checkNil = Label();
            int step = Label();
            var routes = arms.Select(arm => (arm.Key, arm.Value, Entry: Label())).ToArray();
            owner.EmitTupleCheck(0, 2, checkList);
            owner.EmitTuplePart(0, 0, 2);
            owner.EmitTuplePart(0, 1, 3);
            EmitAtomMatrixSelection(2, checkList, routes.Select(arm => (arm.Key, arm.Entry)));
            foreach (var route in routes.Reverse())
            {
                Mark(route.Entry);
                EmitProjectionTest(IsBinary, 1, checkList);
                var arm = route.Value;
                if (arm.Cleanup is null)
                {
                    owner.EmitClosureAllocation(0, 4, 1);
                }
                else
                {
                    owner.Op(AllocateHeap, BeamWire.UnsignedTag, 1);
                    owner.EmitClosureHeap(0, 4, 1);
                    SaveOutgoingX(0, 0);
                }

                owner.EmitDeclaredFunctionReference(arm.Reference, arm.Entry, 0);
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    2
                );
                owner.MoveRegister(
                    XRegisterTag,
                    3,
                    XRegisterTag,
                    1
                );
                if (arm.Cleanup is not { } cleanup)
                {
                    EmitPreparedTail(arm.Invoke, location);
                    continue;
                }

                var at = EmitBranchCall(arm.Invoke, location);
                owner.Op(Swap, YRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                EmitBranchCall(cleanup, at);
                ReloadOutgoingY(0, 0);
                owner.EmitFrameReturn(1);
            }

            Mark(checkList);
            owner.EmitNonemptyList(1, checkNil);
            owner.EmitListParts(
                1,
                XRegisterTag,
                2,
                XRegisterTag,
                3
            );
            owner.EmitNilTest(XRegisterTag, 3, step);
            EmitProjectionTest(IsBinary, 2, step);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            EmitPreparedTail(single, location);
            Mark(checkNil);
            owner.EmitNilTest(XRegisterTag, 1, step);
            owner.EmitConstant(initial, 1);
            EmitPreparedTail(restart, location);

            Mark(step);
            EmitFrameAllocation(2, 2);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(0, 1);
            var previous = EmitBranchCall(read, location);
            EmitPayloadFold(new(
                choice,
                triple,
                pair,
                null
            ), 2, previous);

            return true;
        }
    }
}
