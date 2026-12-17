using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProjectedEffect(FunctionDefinition function)
        {
            if (!function.IsRecursiveListMapper || function.IsStrictRecursiveListMapper || function.HasProvenRecursiveTupleInput
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.List { Items: [Pattern.Tuple tuple], Tail: Pattern.Variable cursor }],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Call effect,
                            Expr.Call { DynamicRemote: false, Module: null } next]
                    }
                },
                {
                    Guard: null, Patterns: [Pattern.List { Items: [var ignored], Tail: Pattern.Variable rest }],
                    Body: Expr.Call { Module: null, DynamicRemote: false } retry
                },
                { Guard: null, Patterns: [var nil], Body: Expr.Literal { Value: Nil } },
                { Guard: null, Body: Expr.Call failure }]
                || !IsWildcard(ignored) || !IsEmptyListPattern(nil) || !IsRecursiveListGeneratorFailure(failure)
                || !MatchesVariables(next.Arguments, cursor) || !MatchesVariables(retry.Arguments, rest)
                || next.Function != function.Name || retry.Function != function.Name
                || !TryResolveOrdinaryCallTarget(effect, out _)
                || !HasUnconditionalParameters(function.Clauses[0] with { Patterns = [.. tuple.Items, cursor] }))
            {
                return false;
            }

            // Project directly to the consuming argument before installing
            // constants. The projection can overwrite its tuple on the last read.
            if (effect.Arguments.OfType<Expr.Variable>().ToArray() is not [var argument]
                || effect.Arguments.Any(arg => arg is not (Expr.Variable or Expr.Literal)))
            {
                return false;
            }

            int destination = effect.Arguments.ToList().IndexOf(argument);
            int field = tuple.Items.ToList().FindIndex(item => item is Pattern.Variable v && v.Name == argument.Name);
            if (field < 0 || argument.Name == VariableScopeNames.Wildcard)
            {
                return false;
            }

            int reject = Label();
            int empty = Label();
            int entry = entries[(function.Name, 1)];
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            EmitTupleShapeTest(
                XRegisterTag,
                1,
                tuple.Items.Count,
                reject
            );
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(0, 0);
            owner.EmitTuplePart(1, field, destination);
            for (int index = 0; index < effect.Arguments.Count; index++)
            {
                if (effect.Arguments[index] is Expr.Literal constant)
                {
                    owner.EmitConstant(constant.Value, index);
                }
            }

            EmitBranchCall(effect, location);
            ReloadOutgoingY(0, 0);
            EmitTailLocal(entry, 1, 1);
            Mark(reject);
            EmitRecursiveListMappingRejection(function, entry, 1);
            EmitRecursiveListMappingEnd(function, empty);

            return true;
        }

        private bool TryEmitWrappedProjection(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Body: Expr.Case
                    {
                        Value: Expr.Call producer, Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Tuple
                            {
                                Items: [Pattern.Literal { Value: Atom outer },
                    Pattern.Tuple { Items: [Pattern.Literal { Value: Atom inner }, Pattern.Variable value] }]
                            }],
                            Body: Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable projected] }
                        },
                        { Guard: null, Patterns: [Pattern.Variable other], Body: Expr.Variable returned }]
                    }
                } clause]
                || !HasUnconditionalParameters(clause) || !DistinctBindings(value) || !DistinctBindings(other)
                || value.Name != projected.Name || returned.Name != other.Name)
            {
                return false;
            }

            var parameters = clause.Patterns.Cast<Pattern.Variable>().Select(p => p.Name).ToArray();
            if (parameters.Contains(value.Name) || parameters.Contains(other.Name)
                || ReadEntryCall(producer, parameters) is not { } call)
            {
                return false;
            }

            // Both failures return the untouched result. Keep it in X0 until
            // the final projection, with the inner tuple rooted across GC.
            int unchanged = Label();
            EmitFrameAllocation(EntryCallLiveCount(call, parameters), 0);
            EmitEntryCall(call);
            owner.EmitRecordTest(
                unchanged,
                XRegisterTag,
                0,
                outer,
                2
            );
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitRecordTest(
                unchanged,
                XRegisterTag,
                1,
                inner,
                2
            );
            EmitOwnedRecordHeap(3, 2);
            owner.EmitTuplePart(1, 1, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(tag.Value);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn();
            Mark(unchanged);
            owner.EmitFrameReturn();

            return true;
        }

        private bool TryEmitCallbackDispatch(FunctionDefinition function)
        {
            if (function.Clauses is not [
                { Guard: null, Patterns: [var nil, Pattern.Variable context, Pattern.Variable input], Body: Expr.Call finish },
                {
                    Guard: null, Patterns: [Pattern.List
                    {
                        Items: [Pattern.Tuple
                        {
                            Items: [Pattern.Variable module,
                    Pattern.Variable predicate]
                        }], Tail: Pattern.Variable rest
                    }, Pattern.Variable saved, Pattern.Variable data],
                    Body: Expr.Case
                    {
                        Value: Expr.Call
                        {
                            Module: ListModuleNames.Module, Function: ListModuleNames.Any,
                            DynamicRemote: false
                        } check, Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }],
                            Body: Expr.Sequence
                            {
                                Items: [
                                    Expr.Match
                                {
                                    Pattern: Pattern.Tuple { Items: [Pattern.Variable hit, Pattern.Variable miss] },
                                    Value: Expr.Call
                                    {
                                        Module: ListModuleNames.Module, Function: ListModuleNames.Partition, DynamicRemote: false,
                                        Arguments: [Expr.Fun
                                        {
                                            SelfName: null, Clauses: [
                                                {
                                                    Guard: null, Patterns: [Pattern.Variable item],
                                                    Body: Expr.Apply { Function: Expr.Variable called, Arguments: [Expr.Variable argument] } invoke
                                                }]
                                        } wrapper,
                                            Expr.Variable list]
                                    } partition
                                },
                                    Expr.Call dispatch]
                            }
                        },
                        {
                            Guard: null, Patterns: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }],
                            Body: Expr.Call { Module: null, DynamicRemote: false } recur
                        }]
                    }
                }]
                || !IsEmptyListPattern(nil) || !DistinctBindings(context, input) || !MatchesVariables(finish.Arguments, context, input)
                || !TryResolveOrdinaryCallTarget(finish, out _) || !DistinctBindings(
                    module,
                    predicate,
                    rest,
                    saved,
                    data,
                    hit,
                    miss
                )
                || !MatchesVariables(check.Arguments, predicate, data) || list.Name != data.Name || !DistinctBindings(item, predicate)
                || called.Name != predicate.Name || item.Name != argument.Name
                || ReadFixedApply(dispatch) is not { Module: Expr.Variable receiver, Function: Expr.Literal { Value: Atom member }, Arguments: var actual }
                || receiver.Name != module.Name || !MatchesVariables(
                    actual,
                    saved,
                    miss,
                    hit
                )
                || recur.Function != function.Name || !MatchesVariables(
                    recur.Arguments,
                    rest,
                    saved,
                    data
                ))
            {
                return false;
            }

            // Every seed is a proper list of pairs containing a unary fun.
            // The sole recursive edge consumes one cell without changing its tail.
            bool seeded = false;
            if (!HasOnlyLocalCalls(
                function,
                3,
                (caller, site) =>
            {
                if (ReferenceEquals(site, recur))
                {
                    return true;
                }

                if (ReadCallbackTable(caller) is not { } plan || !ReferenceEquals(site, plan.Tail)
                    || plan.Items.Any(row => row.Reference.Arity != 1))
                {
                    return false;
                }

                seeded = true;

                return true;
            }
            ) || !seeded)
            {
                return false;
            }

            const int frame = 5;
            int retry = Label();
            int done = Label();
            owner.EmitNonemptyList(0, done);
            EmitFrameAllocation(3, frame);
            SaveOutgoingX(2, 3);
            SaveOutgoingX(1, 4);
            owner.EmitListParts(
                0,
                XRegisterTag,
                0,
                YRegisterTag,
                2
            );
            SaveRequestField(0, 0, 1);
            SaveRequestField(0, 1, 0);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            var at = EmitBranchCall(check, location);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, retry);

            // The old predicate and list cursor are dead after capturing the fun.
            // Keep the module and first argument across partition/2.
            variables.Add(predicate.Name, 0);
            owner.provenCallbackSites.Add(invoke);
            EmitGeneralClosure(wrapper);
            variables.Remove(predicate.Name);
            ReloadOutgoingY(3, 1);
            owner.MoveRegister(
                YRegisterTag,
                1,
                YRegisterTag,
                3
            );
            EmitRangeTrim(3, 2);
            at = EmitBranchCall(partition, at);
            owner.EmitTuplePart(0, 0, 2);
            owner.EmitTuplePart(0, 1, 1);
            ReloadOutgoingY(0, 3);
            owner.EmitConstant(member, 4);
            ReloadOutgoingY(1, 0);
            owner.EmitCallLine(dispatch, at);
            owner.Op(TailDynamicApply, BeamWire.UnsignedTag, 3);
            owner.Operand(BeamWire.UnsignedTag, 2);

            Mark(retry);
            ReloadOutgoingY(3, 2);
            ReloadOutgoingY(4, 1);
            ReloadOutgoingY(2, 0);
            EmitTailLocal(owner.LocalCallTarget(function.Name, 3, entries[(function.Name, 3)]), 3, frame);
            Mark(done);
            owner.MoveToX0(XRegisterTag, 1);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            EmitPreparedTail(finish, location);

            return true;
        }

        private bool TryEmitCallbackPaths(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            if (ReadCallbackTable(function) is { } plan)
            {
                EmitCallbackTable(plan);

                return true;
            }

            return TryEmitCallbackChain(function) || TryEmitCallbackDispatch(function) || TryEmitMixedMembership(function)
                || TryEmitProjectedEffect(function) || TryEmitWrappedProjection(function);
        }

        private const string SafeFunctionCallAtom = "safe";

        // A recursive edge only carries a fact. Require at least one seed,
        // refuse escaping functions and follow only unchanged lexical bindings.
        private HashSet<string>? ReadPredicateTargets(FunctionDefinition root, int position, Expr.Call recurrence)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled)
            {
                return null;
            }

            var targets = new HashSet<string>(StringComparer.Ordinal);
            var active = new HashSet<(string, int, int)>();

            return Resolve(root, position) && targets.Count != 0 ? targets : null;

            bool Resolve(FunctionDefinition target, int slot)
            {
                var key = (target.Name, target.Arity, slot);
                if (!active.Add(key) || owner.IsDeclaredNative((target.Name, target.Arity)))
                {
                    return false;
                }

                bool seeded = false;
                bool closed = HasOnlyLocalCalls(
                    target,
                    target.Arity,
                    (caller, call) =>
                {
                    if (caller.Name == target.Name && caller.Arity == target.Arity)
                    {
                        return ReferenceEquals(call, recurrence)
                            || caller.IsRecursiveListMapper && caller.Clauses[0].Patterns[slot] is Erlang.Pattern.Variable capture
                            && call.Arguments[slot] is Expr.Variable carried && carried.Name == capture.Name
                            && caller.Clauses[0].Body is Expr.List { Tail: var next } && ReferenceEquals(next, call);
                    }

                    seeded = true;
                    if (call.Arguments[slot] is Expr.FunctionReference { Arity: 1 } reference)
                    {
                        var signature = (reference.Name, reference.Arity);
                        if (!localFunctions.TryGetValue(signature, out var predicate) || owner.IsDeclaredNative(signature)
                            || !predicate.Clauses.All(branch => IsBooleanResult(branch.Body)))
                        {
                            return false;
                        }

                        targets.Add(reference.Name);

                        return true;
                    }

                    if (call.Arguments[slot] is not Expr.Variable argument)
                    {
                        return false;
                    }

                    foreach (var clause in caller.Clauses)
                    {
                        var body = LocalFunctionEntries.Walk(clause.Body).ToArray();
                        if (!body.Any(expression => ReferenceEquals(expression, call)))
                        {
                            continue;
                        }

                        // An inner parameter or generator can hide an outer name.
                        foreach (var expression in body)
                        {
                            if (expression is Expr.Fun fun
                                && (fun.SelfName == argument.Name || fun.Clauses.Any(branch => branch.Patterns.Any(
                                    pattern => pattern is not Erlang.Pattern.Variable parameter || parameter.Name == argument.Name)))
                                || expression is Expr.ListComprehension query && query.Qualifiers.Any(qualifier =>
                                    qualifier is ComprehensionQualifier.Generator generator
                                    && (generator.Pattern is not Erlang.Pattern.Variable item || item.Name == argument.Name))
                                || expression is Expr.MapComprehension or Expr.BinaryComprehension)
                            {
                                return false;
                            }
                        }

                        int index = Array.FindIndex(clause.Patterns.ToArray(),
                            pattern => pattern is Erlang.Pattern.Variable parameter && parameter.Name == argument.Name);

                        return index >= 0 && Resolve(caller, index);
                    }

                    return false;
                }
                );
                active.Remove(key);

                return closed && seeded;
            }
        }

        private bool TryEmitPredicateScan(FunctionDefinition function)
        {
            if (recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [
                    Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail },
                    Erlang.Pattern.Variable a, Erlang.Pattern.Variable b],
                    Body: Expr.Case { Value: Expr.Apply { Function: Expr.Variable predicate, Arguments: [Expr.Variable input] } apply } choice
                },
                { Guard: null, Patterns: [var nil, Erlang.Pattern.Variable x, Erlang.Pattern.Variable y], Body: var onEmpty }
                ] || !IsEmptyListPattern(nil) || !DistinctBindings(
                    head,
                    tail,
                    a,
                    b
                )
                || input.Name != head.Name || !ReadBooleanBranches(choice, out var yes, out var no)
                || !entries.TryGetValue((function.Name, function.Arity), out int entry))
            {
                return false;
            }

            bool replace = predicate.Name == b.Name;
            Expr.Call recur;
            if (replace)
            {
                if (yes is not Expr.List { Items: [Expr.Variable value], Tail: Expr.Variable keep }
                    || value.Name != a.Name || keep.Name != tail.Name
                    || no is not Expr.List { Items: [Expr.Variable first], Tail: Expr.Call rest } || first.Name != head.Name
                    || IsWildcard(x) || !IsWildcard(y)
                    || onEmpty is not Expr.List { Items: [Expr.Variable singleton], Tail: null } || singleton.Name != x.Name)
                {
                    return false;
                }

                recur = rest;
            }
            else
            {
                if (predicate.Name != a.Name || yes is not Expr.Variable selected || selected.Name != head.Name
                    || no is not Expr.Call rest || !IsWildcard(x) || IsWildcard(y)
                    || onEmpty is not Expr.Variable fallback || fallback.Name != y.Name)
                {
                    return false;
                }

                recur = rest;
            }

            if (!IsThreadEdge(recur, function) || !MatchesVariables(
                recur.Arguments,
                tail,
                a,
                b
            )
                || ReadPredicateTargets(function, replace ? 2 : 1, recur) is not { } targets)
            {
                return false;
            }

            int failure = owner.nextLabel - 2;
            int miss = Label();
            int empty = Label();
            int frame = function.Arity + 1;
            owner.EmitNonemptyList(0, empty);
            EmitFrameAllocation(function.Arity, frame);
            SaveOutgoingX(2, 2);
            SaveOutgoingX(1, 3);
            owner.EmitListParts(
                0,
                YRegisterTag,
                1,
                YRegisterTag,
                0
            );
            ReloadOutgoingY(1, 0);
            if (targets.Count != 1 && replace)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    1
                );
            }

            var at = apply.SourceLine == 0 ? location : new BeamSourceLocation(location.File, apply.SourceLine);
            if (at != location)
            {
                owner.EmitLine(at);
            }

            if (targets.Count == 1)
            {
                Call(null, targets.Single(), 1);
            }
            else
            {
                owner.Op(CallFunTyped, AtomTag, owner.Intern(SafeFunctionCallAtom));
                owner.Operand(BeamWire.UnsignedTag, 1);
                owner.EmitTypedRegister(1, FunTypeBits);
            }

            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, miss);
            if (replace)
            {
                EmitOwnedRecordHeap(ConsHeapWords, 0);
                owner.Op(PutList, YRegisterTag, 3);
                owner.Operand(YRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
            }
            else
            {
                ReloadOutgoingY(1, 0);
            }

            owner.EmitFrameReturn(frame);
            Mark(miss);
            ReloadOutgoingY(2, 2);
            ReloadOutgoingY(3, 1);
            ReloadOutgoingY(0, 0);
            if (replace)
            {
                owner.MoveRegister(
                    YRegisterTag,
                    1,
                    YRegisterTag,
                    3
                );
                EmitRangeTrim(frame - 1, 1);
                var next = CallLocation(recur, at);
                if (next != at)
                {
                    owner.EmitLine(next);
                }

                owner.EmitRecursiveCons(entry, function.Arity);
            }
            else
            {
                EmitTailLocal(entry, function.Arity, frame);
            }

            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            if (replace)
            {
                EmitOwnedRecordHeap(ConsHeapWords, 2);
                owner.Op(PutList, XRegisterTag, 1);
                owner.LiteralOperand(Nil.Value);
                owner.Operand(XRegisterTag, 0);
            }
            else
            {
                owner.MoveToX0(XRegisterTag, 2);
            }

            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitClosedListCallback(FunctionDefinition function)
        {
            if (TryEmitPredicateScan(function))
            {
                return true;
            }

            if (recursiveClosure is not null || function.Arity != 3
                || function.Clauses is not
                [
                { Guard: null, Patterns: [Pattern.Variable emptyKey, Pattern.Variable emptyFun, var empty], Body: var emptyResult },
                {
                    Guard: null,
                    Patterns:
                        [
                            Pattern.Variable key,
                            Pattern.Variable callback,
                            Pattern.List { Items: [Pattern.Variable matching], Tail: Pattern.Variable unused }
                        ],
                    Body: Expr.Apply { Function: Expr.Variable invoked, Arguments: [] } apply
                },
                {
                    Guard: null,
                    Patterns:
                        [
                            Pattern.Variable original,
                            Pattern.Variable originalCallback,
                            Pattern.List { Items: [Pattern.Variable ignored], Tail: Pattern.Variable rest }
                        ],
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false,
                        Arguments: [Expr.Variable nextKey, Expr.Variable nextCallback, Expr.Variable nextList]
                    } tail
                }
                ]
                || ListEntryTest(empty) != IsNil || !DistinctBindings(emptyKey, emptyFun)
                || matching.Name != key.Name || key.Name == VariableScopeNames.Wildcard
                || callback.Name != invoked.Name || callback.Name == key.Name || callback.Name == VariableScopeNames.Wildcard
                || unused.Name != VariableScopeNames.Wildcard || ignored.Name != VariableScopeNames.Wildcard
                || !DistinctBindings(original, originalCallback, rest)
                || original.Name != nextKey.Name || originalCallback.Name != nextCallback.Name
                || rest.Name != nextList.Name || tail.Function != function.Name
                || !entries.TryGetValue((function.Name, function.Arity), out int entry)
                || !AttributeLiteral.TryNormalizeConstant(emptyResult, out Term result)
                || ReadClosedArgumentAtom(function, 0) is not { } atom
                || ReadClosedArgumentFact(function, 1, ReadFunctionArgument) is not { Arity: 0 })
            {
                return false;
            }

            int failure = owner.nextLabel - 2;
            int recur = Label();
            int emptyList = Label();
            const int list = 2;
            const int head = list + 1;
            owner.EmitNonemptyList(list, emptyList);
            owner.EmitListParts(
                list,
                XRegisterTag,
                head,
                XRegisterTag,
                list
            );
            owner.Op(ExactEqualTest, LabelTag, recur);
            owner.Operand(XRegisterTag, head);
            owner.LiteralOperand(atom);
            EmitFrameAllocation(list, 0);
            owner.MoveToX0(XRegisterTag, 1);
            if (apply.SourceLine != 0)
            {
                owner.EmitLine(new(location.File, apply.SourceLine));
            }

            owner.Op(CallFunTyped, AtomTag, owner.Intern(SafeFunctionCallAtom));
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.EmitTypedRegister(0, FunTypeBits);
            owner.EmitFrameReturn(0);
            Mark(recur);
            owner.Op(TailLocalCall, BeamWire.UnsignedTag, function.Arity);
            owner.Operand(LabelTag, entry);
            Mark(emptyList);
            owner.Op(IsNil, LabelTag, failure);
            owner.Operand(XRegisterTag, list);
            owner.EmitConstant(result, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private static ClosedFunctionArity? ReadFunctionArgument(Expr expression) => expression switch
        {
            Expr.Fun { Clauses: [var clause, ..] } => new(clause.Patterns.Count),
            Expr.FunctionReference reference => new(reference.Arity),
            _ => null
        };

        private sealed record ClosedFunctionArity(int Arity);
    }
}
