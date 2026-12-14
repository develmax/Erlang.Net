using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitPayloadFormatTail(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [var first, var second] || function.Arity < 2 || function.Arity >= FirstReservedXRegister
                || first.Patterns[1] is not Erlang.Pattern.Tuple
                {
                    Items: [
                    Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable value]
                }
                || Read(first, value) is not { } selected || Read(second, null) is not { } fallback)
                return false;

            int next = Label();
            EmitDetailRecordTest(
                1,
                2,
                tag,
                next
            );
            selected();
            Mark(next);
            fallback();

            return true;

            Action? Read(Clause row, Erlang.Pattern.Variable? projected)
            {
                var bindings = row.Patterns.ToArray();
                if (projected is not null)
                    bindings[1] = projected;

                if (!IndependentVariables(bindings) || bindings.Any(IsWildcard)
                    || !IsUnaryEntryTest(row.Guard, AutoImportNames.IsAtom, (Erlang.Pattern.Variable)bindings[0])
                    || row.Body is not Expr.Call
                    {
                        Arguments: [var message, Expr.List
                        {
                            Tail: null, Items: [.., Expr.Variable last]
                        } list]
                    } call
                    || ((Erlang.Pattern.Variable)bindings[1]).Name != last.Name
                    || !TryFoldSourceConstant(message, out var literal) || !TryResolveOrdinaryCallTarget(call, out _))
                    return null;

                var terms = new List<int>();
                foreach (var item in list.Items.SkipLast(1).Reverse())
                {
                    if (item is not Expr.Variable variable)
                        return null;

                    int index = Array.FindIndex(bindings, bound => ((Erlang.Pattern.Variable)bound).Name == variable.Name);
                    if (index < 0 || index == 1)
                        return null;

                    terms.Add(index);
                }

                return () =>
                {
                    EmitProjectionTest(IsAtom, 0, failure);
                    EmitOwnedRecordHeap(list.Items.Count * ConsHeapWords, function.Arity);
                    if (projected is not null)
                        owner.EmitTuplePart(1, 1, 1);

                    EmitWindowSingleton(XRegisterTag, 1, 1);
                    foreach (int index in terms)
                        EmitBranchCons(() => owner.Operand(XRegisterTag, index), 1, 1);

                    owner.EmitConstant(literal, 0);
                    EmitPreparedTail(call, location);
                };
            }
        }

        private bool IsBoundFunctionTest(Expr? guard, Erlang.Pattern.Variable subject, int arity) =>
            guard is Expr.Call
            {
                Function: AutoImportNames.IsFunction,
                Arguments: [Expr.Variable tested, Expr.Literal { Value: Integer count }]
            } test
            && owner.ResolvesErlangBif(test) && subject.Name == tested.Name && !IsWildcard(subject) && count.Value == arity;

        private bool HasGuardedFunctionColumn(FunctionDefinition target, int column, int arity)
        {
            bool seeded = false;

            return HasOnlyLocalCalls(
                target,
                target.Arity,
                (caller, site) =>
            {
                if (site.Arguments[column] is not Expr.Variable actual)
                    return false;

                foreach (var row in caller.Clauses)
                {
                    if (!HasUnshadowedInvocation(row, site))
                        continue;

                    if (caller.Name == target.Name && caller.Arity == target.Arity)
                        return row.Patterns[column] is Erlang.Pattern.Variable carried
                            && !IsWildcard(carried) && carried.Name == actual.Name;

                    if (row.Patterns.OfType<Erlang.Pattern.Variable>().Any(parameter =>
                        parameter.Name == actual.Name && IsBoundFunctionTest(row.Guard, parameter, arity)))
                    {
                        seeded = true;

                        return true;
                    }
                }

                return false;
            }
            ) && seeded;
        }

        private bool TryEmitCheckedCaptureList(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || owner.receiveScratchRegisters is not null
                || recursiveClosure is not { SelfName: null, GuardFailure: not null, CaptureCount: 1, LexicalOwner: { } parent }
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                    Erlang.Pattern.Variable key, Erlang.Pattern.Variable data]
                        }, Erlang.Pattern.Variable callback],
                        Body: Expr.Call
                        {
                            Arguments: [var format, Expr.List
                            {
                                Tail: null, Items: [
                        Expr.Variable id, Expr.Apply { Function: Expr.Variable use, Arguments: [var prefix, Expr.Variable right] } invoke]
                            }]
                        } target
                    }]
                || !DistinctBindings(key, data, callback) || id.Name != key.Name || right.Name != data.Name || use.Name != callback.Name
                || !TryFoldSourceConstant(format, out var message) || !TryFoldSourceConstant(prefix, out var constant)
                || !TryResolveOrdinaryCallTarget(target, out _)
                || !parent.Clauses.Any(clause => IsBoundFunctionTest(clause.Guard, callback, invoke.Arguments.Count)
                    && clause.Body is Expr.Sequence
                    {
                        Items: [.., Expr.Call
                        {
                            Arguments: [
                        Expr.Fun { Clauses: [{ Body: var body }] }, Expr.Variable]
                        }]
                    } && ReferenceEquals(body, target)))
                return false;

            int invalid = Label();
            EmitTupleArityGuard(0, 2, invalid);
            EmitFrameAllocation(2, 1);
            SaveRequestField(0, 0, 0);
            owner.EmitTuplePart(0, 1, 0);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(constant, 0);
            var at = location;
            owner.EmitArithmeticLine(invoke.SourceLine, ref at);
            owner.Op(CallFunTyped, AtomTag, owner.Intern(SafeFunctionCallAtom));
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTypedRegister(2, FunTypeBits);
            EmitOwnedRecordHeap(2 * ConsHeapWords, 1);
            EmitWindowSingleton(XRegisterTag, 0, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 1);
            owner.EmitConstant(message, 0);
            EmitProtectedProjectionTail(target, 1, at);
            Mark(invalid);
            EmitClosureFailureCall(1);

            return true;
        }

        private bool TryEmitGroupedPayloadActions(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, var nil] },
                        Erlang.Pattern.Variable ignored], Body: Expr.Call empty
                },
                {
                    Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom repeated }, Erlang.Pattern.Variable list] },
                        Erlang.Pattern.Variable callback], Guard: { } guard,
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Call prefix, Expr.Call
                        {
                            Arguments: [Expr.Fun { SelfName: null } apply, Expr.Variable values]
                        } each]
                    }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom fail },
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom kind }, Erlang.Pattern.Variable id, var stop] }]
                    },
                        Erlang.Pattern.Variable unused], Body: Expr.Call final
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom sameFail },
                        Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom sameKind }, Erlang.Pattern.Variable item,
                            Erlang.Pattern.Variable rest]
                        }]
                    }, Erlang.Pattern.Variable pass],
                    Body: Expr.Sequence { Items: [Expr.Call notify, Expr.Call resume] }
                },
                { Guard: null, Patterns: [Erlang.Pattern.Variable other, Erlang.Pattern.Variable skip], Body: Expr.Call fallback }]
                || !tag.Equals(repeated) || fail.Equals(tag) || !fail.Equals(sameFail) || !kind.Equals(sameKind)
                || !DistinctBindings(list, callback) || list.Name != values.Name || !HasClosureInputs(apply, [list, callback], callback)
                || guard is not Expr.Call { Arguments: [_, Expr.Literal { Value: Integer count }] }
                || count.Value < 0 || count.Value > BeamWire.MaximumArity || !IsBoundFunctionTest(guard, callback, (int)count.Value)
                || !HasGuardedFunctionColumn(function, 1, (int)count.Value)
                || !IsEmptyListPattern(stop) || IsWildcard(id) || !IndependentVariables([unused], id)
                || !DistinctBindings(item, rest, pass) || !MatchesVariables(resume.Arguments, rest, pass)
                || IsWildcard(other) || !IndependentVariables([skip], other)
                || ReadEntryCall(empty, []) is not { } blank || ReadEntryCall(prefix, []) is not { } start
                || !new[] { empty, prefix, each, final, notify, resume, fallback }.All(call => TryResolveOrdinaryCallTarget(call, out _))
                || !Singleton(final, id, out var last) || !Singleton(notify, item, out var alert) || !Singleton(fallback, other, out var generic))
                return false;

            if (nil is AliasPattern alias && (!TryReadPatternAlias(alias, out var bound, out nil) || !IndependentVariables([bound], ignored))
                || !IsEmptyListPattern(nil))
                return false;

            int present = Label();
            int more = Label();
            int trouble = Label();
            int handle = Label();
            int defaultCase = Label();
            EmitTupleArityGuard(0, 2, defaultCase);
            owner.EmitTuplePart(0, 0, 2);
            owner.EmitTuplePart(0, 1, 3);
            EmitTagPair(
                2,
                tag,
                present,
                fail,
                trouble,
                defaultCase
            );
            Mark(present);
            EmitProjectionTest(IsNil, 3, more);
            EmitEntryCallArguments(blank);
            EmitPreparedTail(empty, location);
            Mark(more);
            EmitFrameAllocation(4, 2);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(1, 1);
            EmitEntryCall(start);
            owner.EmitClosureAllocation(1, 0, 1);
            var saved = variables;
            variables = new(StringComparer.Ordinal) { [callback.Name] = 1 };
            try
            {
                EmitGeneralClosure(apply, heapChecked: true);
            }
            finally
            {
                variables = saved;
            }

            ReloadOutgoingY(0, 1);
            EmitProtectedProjectionTail(each, 2, CallLocation(prefix, location));
            Mark(trouble);
            EmitDetailRecordTest(
                3,
                3,
                kind,
                defaultCase
            );
            owner.EmitTuplePart(3, 1, 0);
            owner.EmitTuplePart(3, 2, 2);
            EmitProjectionTest(IsNil, 2, handle);
            Finish(last, final);

            Mark(handle);
            EmitFrameAllocation(3, 2, ConsHeapWords);
            SaveOutgoingX(2, 0);
            SaveOutgoingX(1, 1);
            EmitWindowSingleton(XRegisterTag, 0, 1);
            owner.EmitConstant(alert, 0);
            var at = EmitBranchCall(notify, location);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(0, 0);
            EmitProtectedProjectionTail(resume, 2, at);
            Mark(defaultCase);
            Finish(generic, fallback);

            return true;

            static bool Singleton(Expr.Call call, Erlang.Pattern.Variable input, out Term value)
            {
                value = null!;

                return call.Arguments is [var format, Expr.List { Tail: null, Items: [Expr.Variable field] }]
                    && input.Name == field.Name && TryFoldSourceConstant(format, out value);
            }

            void Finish(Term literal, Expr.Call destination)
            {
                EmitOwnedRecordHeap(ConsHeapWords, 1);
                EmitWindowSingleton(XRegisterTag, 0, 1);
                owner.EmitConstant(literal, 0);
                EmitPreparedTail(destination, location);
            }
        }
    }
}
