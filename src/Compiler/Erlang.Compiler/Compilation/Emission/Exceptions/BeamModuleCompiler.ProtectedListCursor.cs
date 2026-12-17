using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool CanEmitCursorOwner(FunctionDefinition function) =>
            recursiveClosure is null && !function.IsInlineFailure && !owner.ModuleOptimizationDisabled
            && (owner.OnLoadFunction is null || owner.SourceModule?.DeclaredNifs is { Count: > 0 })
            && !owner.IsDeclaredNative((function.Name, function.Arity)) && entries.ContainsKey((function.Name, function.Arity));

        // A static local call may target a native implementation. Its
        // current return type and the result of its Erlang stub are unrelated.
        private bool IsOpaqueLocalEdge(Expr.Call call) =>
            call is { DynamicRemote: false, Module: null }
            && entries.ContainsKey((call.Function, call.Arguments.Count));

        private bool TryEmitProtectedListCursor(FunctionDefinition function, int failure)
        {
            if (function.Arity != 2 || !CanEmitCursorOwner(function) || function.Clauses.Count < 3
                || function.Clauses[0] is not
                {
                    Guard: var guard, Patterns: [Erlang.Pattern.Variable state, Erlang.Pattern.Variable data],
                    Body: Expr.Try
                    {
                        After: null, Body: Expr.Call transform,
                        Clauses: [
                        {
                            Guard: null, Patterns: [var empty],
                            Body: Expr.Call { Arguments: [Expr.Variable ctx, var seed] } restart
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable only], Tail: null }],
                            Body: Expr.Call single
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.List
                            {
                                Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail
                            }],
                            Body: Expr.Case
                            {
                                Value: Expr.Call step, Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [Erlang.Pattern.Literal { Value: Atom longKey },
                                                    Erlang.Pattern.Variable remainder, Erlang.Pattern.Variable output]
                                    }],
                                    Body: Expr.Tuple
                                    {
                                        Items: [Expr.Literal { Value: Atom longTag },
                                                    Expr.List { Items: [Expr.Variable first], Tail: Expr.Variable rest },
                                                    Expr.Variable chunk]
                                    }
                                },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [Erlang.Pattern.Literal { Value: Atom shortKey }, Erlang.Pattern.Variable part]
                                    }],
                                    Body: Expr.Tuple
                                    {
                                        Items: [Expr.Literal { Value: Atom shortTag }, Expr.Variable pending, Expr.Variable last]
                                    }
                                }]
                            } choice
                        }],
                        Catches: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [var kind, var reason, var trace] }],
                            Body: Expr.Call error
                        }]
                    } attempt
                }
                || !IsUnaryBif(guard, AutoImportNames.IsList, data) || !MatchesVariables(transform.Arguments, data)
                || transform.DynamicRemote || transform.Module is null && !IsOpaqueLocalEdge(transform)
                || !IsEmptyListPattern(empty) || ctx.Name != state.Name || !TryFoldSourceConstant(seed, out var initial)
                || !DistinctBindings(state, data, only) || !DistinctBindings(
                    state,
                    data,
                    head,
                    tail,
                    remainder,
                    output
                )
                || !DistinctBindings(
                    state,
                    data,
                    head,
                    tail,
                    part
                ) || !MatchesVariables(single.Arguments, state, only)
                || !MatchesVariables(step.Arguments, state, head)
                || new[] { restart, single, step }.Any(call => !IsOpaqueLocalEdge(call) || call.Function != function.Name)
                || first.Name != remainder.Name || rest.Name != tail.Name || chunk.Name != output.Name
                || pending.Name != tail.Name || last.Name != part.Name
                || !IsWildcard(kind) || !IsWildcard(reason) || !IsWildcard(trace)
                || ReadEntryCall(error, [], allowControlTransfer: true) is not { } recovery)
            {
                return false;
            }

            var routes = new SortedDictionary<Atom, (Term Value, Expr.Call Call)>(AtomDispatchOrder);
            foreach (var clause in function.Clauses.Skip(1))
            {
                if (clause is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable resource]
                        }, Erlang.Pattern.Variable input],
                        Body: Expr.Call { Arguments: [Expr.Variable target, Expr.Variable source, var option] } call
                    }
                    || !DistinctBindings(resource, input) || target.Name != resource.Name || source.Name != input.Name
                    || !TryFoldSourceConstant(option, out var value) || !IsOpaqueLocalEdge(call)
                    || !routes.TryAdd(key, (value, call)))
                {
                    return false;
                }
            }

            int multiple = Label();
            int wide = Label();
            int narrow = Label();
            int none = Label();
            int caught = Label();
            int dispatch = Label();
            var branches = routes.Select(row => (row.Key, row.Value, Entry: Label())).ToArray();
            int invalid = Label();
            int unmatched = Label();

            EmitProjectionTest(IsList, 1, dispatch);
            EmitFrameAllocation(2, 2);
            SaveOutgoingX(0, 0);
            owner.Op(TryEnter, YRegisterTag, 1);
            owner.Operand(LabelTag, caught);
            owner.MoveToX0(XRegisterTag, 1);
            var at = EmitBranchCall(transform, location);
            owner.Op(TryEnd, YRegisterTag, 1);

            // No type guarantee on transform: retain the try_clause exit.
            // The suffix occupies the retired handler slot.
            owner.EmitNonemptyList(0, none);
            owner.EmitListParts(
                0,
                XRegisterTag,
                0,
                YRegisterTag,
                1
            );
            owner.EmitNilTest(YRegisterTag, 1, multiple);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            EmitProtectedProjectionTail(single, 2, at);

            Mark(multiple);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            owner.EmitSlotKills([0]);
            EmitBranchCall(step, at);
            owner.EmitTupleArityDispatch(invalid, [(2, narrow), (3, wide)]);
            Mark(wide);
            owner.EmitTupleTagTest(longKey, invalid);
            EmitOwnedRecordHeap(4 + ConsHeapWords, 1);
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitTuplePart(0, 2, 0);
            EmitFormatCons(
                XRegisterTag,
                1,
                YRegisterTag,
                1,
                1
            );
            EmitResult(longTag, XRegisterTag);
            Mark(narrow);
            owner.EmitTupleTagTest(shortKey, invalid);
            EmitOwnedRecordHeap(4, 1);
            owner.EmitTuplePart(0, 1, 0);
            EmitResult(shortTag, YRegisterTag);

            Mark(none);
            owner.EmitNilTest(XRegisterTag, 0, unmatched);
            owner.EmitConstant(initial, 1);
            ReloadOutgoingY(0, 0);
            EmitProtectedProjectionTail(restart, 2, at);
            Mark(caught);
            owner.Op(TryCase, YRegisterTag, 1);
            EmitEntryCallArguments(recovery);
            EmitPreparedFrameTail(recovery, location, 2);

            Mark(dispatch);
            owner.EmitTupleCheck(0, 2, failure);
            owner.EmitTuplePart(0, 0, 2);
            owner.EmitTuplePart(0, 1, 3);
            EmitAtomMatrixSelection(2, failure, branches.Select(branch => (branch.Key, branch.Entry)));
            foreach (var branch in branches.Reverse())
            {
                Mark(branch.Entry);
                owner.EmitConstant(branch.Value.Value, 2);
                owner.MoveToX0(XRegisterTag, 3);
                EmitPreparedTail(branch.Value.Call, location);
            }

            EmitBinaryCaseFailure(choice, invalid, 0);
            Mark(unmatched);
            if (attempt.SourceLine > 0)
            {
                owner.EmitLine(new(attempt.PreprocessorFile ?? location.File, attempt.SourceLine));
            }
            owner.Op(TryCaseEnd, XRegisterTag, 0);

            return true;

            void EmitResult(Atom tag, int pendingTag)
            {
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(tag);
                owner.Operand(pendingTag, 1);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(2);
            }
        }
    }
}
