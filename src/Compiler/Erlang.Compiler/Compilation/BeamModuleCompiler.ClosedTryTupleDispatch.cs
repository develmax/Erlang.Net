using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitPairColumnFrames(FunctionDefinition function, int failure)
        {
            if (function.Clauses.Count < 3 || variables.Count != 0
                || ReadPairListEffects(function.Clauses[^1], failure) is not { } otherwise)
            {
                return false;
            }

            // Plan each disjoint constructor before emitting any code. A
            // failed list guard must still see the unmodified tuple in X0.
            var arms = new Dictionary<Atom, Action>();
            for (int i = 0; i < function.Clauses.Count - 1; i++)
            {
                var clause = function.Clauses[i];
                if (!ReadPair(clause, out var key, out var field) || arms.ContainsKey(key))
                {
                    return false;
                }

                Action? emit;
                if (clause.Guard is null)
                {
                    emit = ReadProtectedPairEffect(clause.Body, field);
                }
                else
                {
                    var next = function.Clauses[++i];
                    if (!ReadPair(next, out var other, out var input) || !other.Equals(key) || next.Guard is not null)
                    {
                        return false;
                    }

                    emit = ReadGuardedPairEffect(
                        clause,
                        field,
                        next.Body,
                        input
                    );
                }

                if (emit is null)
                {
                    return false;
                }
                arms.Add(key, emit);
            }

            if (arms.Count < 2)
            {
                return false;
            }

            owner.EmitTupleCheck(0, 2, failure);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            int fallback = Label();
            var labels = arms.Keys.ToDictionary(key => key, _ => Label());
            EmitLiteralBranches(1, fallback, labels.Select(pair => ((Term)pair.Key, pair.Value)).ToArray());
            foreach (var arm in arms.OrderByDescending(pair => pair.Key, Comparer<Atom>.Create(CompareAtoms)))
            {
                Mark(labels[arm.Key]);
                arm.Value();
            }
            Mark(fallback);
            otherwise();

            return true;

            static bool ReadPair(Clause row, out Atom key, out Erlang.Pattern.Variable field)
            {
                if (row.Patterns is [Erlang.Pattern.Tuple
                    { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable value] }]
                    && !IsWildcard(value))
                {
                    key = tag;
                    field = value;

                    return true;
                }

                key = null!;
                field = null!;

                return false;
            }
        }

        private Action? ReadGuardedPairEffect(
            Clause clause,
            Erlang.Pattern.Variable field,
            Expr fallback,
            Erlang.Pattern.Variable other
        )
        {
            if (!IsUnaryEntryTest(clause.Guard, AutoImportNames.IsMap, field)
                || clause.Body is not Expr.Call
                {
                    DynamicRemote: false, Module: null,
                    Arguments: [Expr.Call { DynamicRemote: false, Module: not null } convert]
                } outer
                || !MatchesVariables(convert.Arguments, field) || !entries.TryGetValue((outer.Function, 1), out int entry)
                || fallback is not Expr.Call { DynamicRemote: false, Module: null } direct
                || !entries.ContainsKey((direct.Function, 1)) || !MatchesVariables(direct.Arguments, other))
            {
                return null;
            }

            return () =>
            {
                int forward = Label();
                owner.Op(IsMap, LabelTag, forward);
                owner.Operand(XRegisterTag, 2);
                EmitFrameAllocation(3, 0);
                owner.MoveToX0(XRegisterTag, 2);
                EmitBranchCall(convert, location);
                EmitTailLocal(owner.LocalCallTarget(outer.Function, 1, entry), 1, 0);
                Mark(forward);
                owner.MoveToX0(XRegisterTag, 2);
                EmitPreparedTail(direct, location);
            };
        }

        private Action? ReadProtectedPairEffect(Expr body, Erlang.Pattern.Variable field)
        {
            if (body is not Expr.Try
                {
                    Body: Expr.Call { Module: not null, DynamicRemote: false } invoke,
                    Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Variable result],
                            Body: Expr.Sequence
                            {
                                Items: [
                            Expr.Call { Module: not null, DynamicRemote: false, Arguments: [var first, Expr.Variable output] } use,
                            Expr.Call { Module: not null, DynamicRemote: false, Arguments: [var left, var right] } finish]
                            }
                        }]
                } region
                || !DistinctBindings(field, result) || !MatchesVariables(invoke.Arguments, field) || result.Name != output.Name
                || ReadUnconditionalRecovery(region) is not { Module: { } module, DynamicRemote: false } recover
                || !MatchesVariables(recover.Arguments, field) || !TryFoldSourceConstant(first, out var prefix)
                || !TryFoldSourceConstant(left, out var a) || !TryFoldSourceConstant(right, out var b))
            {
                return null;
            }

            return () =>
            {
                int handler = Label();
                EmitFrameAllocation(3, 2);
                SaveOutgoingX(2, 0);
                owner.Op(TryEnter, YRegisterTag, 1);
                owner.Operand(LabelTag, handler);
                owner.MoveToX0(XRegisterTag, 2);
                var at = EmitBranchCall(invoke, location);
                owner.Op(TryEnd, YRegisterTag, 1);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                EmitRangeTrim(2, 0);
                owner.EmitConstant(prefix, 0);
                at = EmitBranchCall(use, at);
                owner.EmitConstant(b, 1);
                owner.EmitConstant(a, 0);
                EmitClosedAtomTail(finish, 0, at);

                Mark(handler);
                owner.Op(TryCase, YRegisterTag, 1);
                ReloadOutgoingY(0, 0);
                owner.EmitCallLine(recover, location);
                owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 1);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(module, recover.Function, 1));
                owner.Operand(BeamWire.UnsignedTag, 2);
            };
        }

        private Action? ReadPairListEffects(Clause clause, int failure)
        {
            if (clause is not
                {
                    Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second] }],
                    Guard: Expr.Binary { Operator: ErlangOperators.AndAlso, Left: var left, Right: var right },
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Call
                        {
                            Module: not null, DynamicRemote: false, Arguments: [var key,
                            Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.Variable input, Right: var suffix } append]
                        } effect,
                        Expr.Call { Module: null, DynamicRemote: false } visit, var result]
                    }
                }
                || !DistinctBindings(first, second) || !IsUnaryEntryTest(left, AutoImportNames.IsList, first)
                || !IsUnaryEntryTest(right, AutoImportNames.IsList, second) || input.Name != first.Name
                || !MatchesVariables(visit.Arguments, second) || !entries.ContainsKey((visit.Function, 1))
                || !TryFoldSourceConstant(key, out var prefix) || !TryFoldSourceConstant(suffix, out var end)
                || !TryFoldSourceConstant(result, out var done))
            {
                return null;
            }

            return () =>
            {
                owner.Op(IsList, LabelTag, failure);
                owner.Operand(XRegisterTag, 1);
                owner.Op(IsList, LabelTag, failure);
                owner.Operand(XRegisterTag, 2);
                EmitFrameAllocation(3, 1);
                SaveOutgoingX(2, 0);
                owner.MoveToX0(XRegisterTag, 1);
                owner.EmitConstant(end, 1);
                var at = location;
                owner.EmitArithmeticLine(append.SourceLine, ref at);
                EmitAppend();
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(prefix, 0);
                at = EmitBranchCall(effect, at);
                ReloadOutgoingY(0, 0);
                EmitRangeTrim(1, 0);
                EmitBranchCall(visit, at);
                owner.EmitConstant(done, 0);
                owner.EmitFrameReturn(0);
            };
        }

        private bool TryEmitGuardedTransformPaths(FunctionDefinition function, int functionInfo)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.IsInlineFailure)
            {
                return false;
            }

            // These paths use only local pattern and liveness facts.
            // No assumptions about callers cross an on_load boundary.
            if (function.Arity == 1 && (TryEmitPairColumnFrames(function, functionInfo) || TryEmitCheckedProtectedInput(function, functionInfo)
                || TryEmitProtectedCallbackChain(function)))
            {
                return true;
            }

            if (!CanUseEntryTypeFacts())
            {
                return false;
            }

            if (TryEmitProtectedStackReport(function))
            {
                return true;
            }

            return function.Arity switch
            {
                1 when function.IsRecursiveListMapper => TryEmitGuardedPairMapper(function),
                1 => TryEmitBoundedConsHead(function) || TryEmitAppendPipeline(function, functionInfo)
                    || TryEmitProperListJoin(function) || TryEmitProtectedZeroApply(function) || TryEmitProtectedListApply(function),
                3 => TryEmitProtectedUnaryApply(function),
                _ => false
            };
        }

        private bool TryEmitBoundedConsHead(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Pattern.List { Items: [Pattern.Variable head], Tail: Pattern.Variable tail }],
                    Guard: Expr.Binary { Operator: ErlangOperators.AndAlso } bounds,
                    Body: Expr.List
                    {
                        Items: [Expr.Binary
                        {
                            Operator: ErlangOperators.Minus or ErlangOperators.Plus,
                            Left: Expr.Variable input
                        } operation],
                        Tail: Expr.Variable rest
                    }
                },
                { Patterns: [Pattern.Variable other], Guard: null, Body: Expr.Variable identity }]
                || !DistinctBindings(head, tail) || !DistinctBindings(other) || other.Name != identity.Name
                || head.Name != input.Name || tail.Name != rest.Name
                || ReadInclusiveListIntegerBound(bounds.Left, head.Name, true) is not long lower
                || ReadInclusiveListIntegerBound(bounds.Right, head.Name, false) is not long upper
                || lower >= upper || lower < BeamBinaryExtractRangeLimits.MinimumEncodedInteger
                || upper > BeamBinaryExtractRangeLimits.MaximumEncodedInteger
                || !TryFoldSourceConstant(operation.Right, out var step) || step is not Integer)
            {
                return false;
            }

            // Retain the original argument through both term-order tests. Only the
            // intersection with the upper bound excludes every non-number.
            int unchanged = Label();
            owner.EmitNonemptyList(0, unchanged);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.Op(IsGreaterOrEqual, LabelTag, unchanged);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(new Integer(lower));
            owner.Op(IsGreaterOrEqual, LabelTag, unchanged);
            owner.LiteralOperand(new Integer(upper));
            owner.EmitTypedRegister(1, AnyTypeBits, lower: lower);
            var current = location;
            owner.EmitArithmeticLine(operation.SourceLine, ref current);
            EmitCheckedArithmetic(operation.Operator, 3);
            owner.EmitTypedRegister(
                1,
                NumberTypeBits,
                lower,
                upper
            );
            owner.LiteralOperand(step);
            owner.Operand(XRegisterTag, 0);
            EmitOwnedRecordHeap(ConsHeapWords, 3);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 2, 0);
            owner.instructions.WriteByte(Return);
            Mark(unchanged);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitGuardedPairMapper(FunctionDefinition function)
        {
            if (function.IsStrictRecursiveListMapper || function.HasProvenRecursiveTupleInput
                || function.HasProvenRecursiveTupleFilterInput || function.Clauses is not [
                {
                    Patterns: [Pattern.List
                    {
                        Items: [Pattern.Tuple { Items: [Pattern.Variable key, Pattern.Variable value] }],
                        Tail: Pattern.Variable cursor
                    }],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.AndAlso,
                        Left: Expr.Call { Function: AutoImportNames.IsList, Arguments: [Expr.Variable first] } left,
                        Right: Expr.Call { Function: AutoImportNames.IsList, Arguments: [Expr.Variable second] } right
                    },
                    Body: Expr.List
                    {
                        Items: [Expr.Tuple
                        {
                            Items: [Expr.Call { Arguments: [Expr.Variable argument] } transform, Expr.Variable field]
                        }],
                        Tail: Expr.Call { Module: null, DynamicRemote: false } next
                    }
                },
                {
                    Guard: null, Patterns: [Pattern.List { Items: [var ignored], Tail: Pattern.Variable rest }],
                    Body: Expr.Call { Module: null, DynamicRemote: false } retry
                },
                { Guard: null, Patterns: [var nil], Body: Expr.Literal { Value: Nil } },
                { Guard: null, Body: Expr.Call failure }]
                || !DistinctBindings(key, value, cursor) || first.Name != key.Name || argument.Name != key.Name
                || second.Name != value.Name || field.Name != value.Name
                || !owner.ResolvesErlangBif(left) || !owner.ResolvesErlangBif(right)
                || !IsWildcard(ignored) || !IsEmptyListPattern(nil) || !IsRecursiveListGeneratorFailure(failure)
                || !MatchesVariables(next.Arguments, cursor) || !MatchesVariables(retry.Arguments, rest)
                || next.Function != function.Name || retry.Function != function.Name
                || !TryResolveOrdinaryCallTarget(transform, out _))
            {
                return false;
            }

            int skip = Label();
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
            owner.EmitTupleCheck(1, 2, skip);
            // A failed field test can retry on the untouched tail without
            // allocating a frame. Reuse the tuple register on its last read.
            for (int index = 0; index < 2; index++)
            {
                int register = 2 - index;
                owner.EmitTuplePart(1, index, register);
                owner.Op(IsList, LabelTag, skip);
                owner.Operand(XRegisterTag, register);
            }

            EmitFrameAllocation(3, 2);
            SaveOutgoingX(1, 0);
            SaveOutgoingX(0, 1);
            owner.MoveToX0(XRegisterTag, 2);
            var current = EmitBranchCall(transform, location);
            owner.Op(Swap, YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            EmitBranchCall(next, current);
            EmitOwnedRecordHeap(3 + ConsHeapWords, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(YRegisterTag, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
            owner.EmitFrameReturn(2);
            Mark(skip);
            EmitRecursiveListMappingRejection(function, entry, 1);
            EmitRecursiveListMappingEnd(function, empty);

            return true;
        }

        private bool TryEmitAppendPipeline(FunctionDefinition function, int functionInfo)
        {
            if (function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [Pattern.Tuple { Items: [Pattern.Variable input, Pattern.Variable saved] }],
                    Body: Expr.Sequence sequence
                }] || !DistinctBindings(input, saved) || sequence.Items.Count < 2
                || sequence.Items[^1] is not Expr.Binary
                {
                    Operator: ErlangOperators.Append, Left: Expr.Variable result,
                    Right: Expr.Binary
                    {
                        Operator: ErlangOperators.Append,
                        Left: var insert,
                        Right: Expr.Binary
                        {
                            Operator: ErlangOperators.Append, Left: Expr.Variable suffix
                        } inner
                    }
                } outer
                || suffix.Name != saved.Name || !TryFoldSourceConstant(inner.Right, out var end)
                || ReadFoldedListMapperPrefix(insert) is not { Length: > 0 } prefix)
            {
                return false;
            }

            var bound = new HashSet<string>(StringComparer.Ordinal) { input.Name, saved.Name };
            var calls = new List<(Expr.Call Call, Term[] Constants)>();
            string current = input.Name;
            foreach (var statement in sequence.Items.Take(sequence.Items.Count - 1))
            {
                if (statement is not Expr.Match
                    {
                        Pattern: Pattern.Variable target,
                        Value: Expr.Call { Arguments: [Expr.Variable argument, ..] } call
                    }
                    || argument.Name != current || IsWildcard(target) || !bound.Add(target.Name)
                    || call.Arguments.Count > FirstReservedXRegister || !TryResolveOrdinaryCallTarget(call, out _))
                {
                    return false;
                }

                var constants = new Term[call.Arguments.Count - 1];
                for (int index = 0; index < constants.Length; index++)
                {
                    if (!TryFoldSourceConstant(call.Arguments[index + 1], out constants[index]))
                    {
                        return false;
                    }
                }

                calls.Add((call, constants));
                current = target.Name;
            }

            if (result.Name != current)
            {
                return false;
            }

            owner.EmitTupleCheck(0, 2, functionInfo);
            EmitFrameAllocation(1, 1);
            owner.EmitTuplePart(0, 0, 1);
            owner.Op(GetTupleElement, XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(YRegisterTag, 0);
            owner.MoveToX0(XRegisterTag, 1);
            var at = location;
            foreach (var operation in calls)
            {
                for (int index = 0; index < operation.Constants.Length; index++)
                {
                    owner.EmitConstant(operation.Constants[index], index + 1);
                }

                at = EmitBranchCall(operation.Call, at);
            }

            // The saved field dies at the inner append. Keep the pipeline's
            // result in its slot until the outer call, even if the inner call fails.
            owner.Op(Swap, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitConstant(end, 1);
            owner.EmitArithmeticLine(inner.SourceLine, ref at);
            EmitAppend();
            EmitAppendPrefixInX1(prefix);
            ReloadOutgoingY(0, 0);
            owner.EmitArithmeticLine(outer.SourceLine, ref at);
            EmitAppendTail(1);

            return true;
        }

        private bool TryEmitProperListJoin(FunctionDefinition function)
        {
            if (function.Clauses is not [
                { Patterns: [var empty], Guard: null, Body: var baseValue },
                {
                    Patterns: [Pattern.List { Items: [Pattern.Variable only], Tail: null }],
                    Guard: null, Body: Expr.Variable singleton
                },
                {
                    Patterns: [Pattern.List { Items: [Pattern.Variable left, Pattern.Variable right], Tail: null }],
                    Guard: null, Body: Expr.Binary
                    {
                        Operator: ErlangOperators.Append, Left: Expr.Variable first,
                        Right: Expr.Binary
                        {
                            Operator: ErlangOperators.Append, Left: var pairPrefix, Right: Expr.Variable second
                        }
                    } pair
                },
                {
                    Patterns: [Pattern.List { Items: [Pattern.Variable head], Tail: Pattern.Variable tail }],
                    Guard: null, Body: Expr.Binary
                    {
                        Operator: ErlangOperators.Append, Left: Expr.Variable element,
                        Right: Expr.Binary
                        {
                            Operator: ErlangOperators.Append, Left: var recursivePrefix,
                            Right: Expr.Call { Module: null, DynamicRemote: false } recur
                        }
                    } many
                }]
                || !IsEmptyListPattern(empty) || !TryFoldSourceConstant(baseValue, out var nil) || nil is not Nil
                || !DistinctBindings(only) || singleton.Name != only.Name
                || !DistinctBindings(left, right) || first.Name != left.Name || second.Name != right.Name
                || !DistinctBindings(head, tail) || element.Name != head.Name
                || recur.Function != function.Name || !MatchesVariables(recur.Arguments, tail)
                || ReadFoldedListMapperPrefix(pairPrefix) is not { Length: > 0 } direct
                || ReadFoldedListMapperPrefix(recursivePrefix) is not { Length: > 0 } recursive)
            {
                return false;
            }

            // Each seed is a proper list on successful return and recursion
            // consumes exactly one cons. A missing proof must keep function_clause.
            bool seeded = false;
            if (!HasOnlyLocalCalls(
                function,
                1,
                (caller, call) =>
                {
                    if (ReferenceEquals(caller, function))
                    {
                        return ReferenceEquals(call, recur);
                    }

                    seeded = true;
                    var source = ResolveBinding(caller, call, call.Arguments[0]);

                    return ProvesProperListReturn(source, []) || ReturnsReversedList(source);
                }
            ) || !seeded)
            {
                return false;
            }

            int longer = Label();
            int one = Label();
            int none = Label();
            owner.EmitNonemptyList(0, none);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.EmitNonemptyList(0, one);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                3
            );
            owner.Op(IsNil, LabelTag, longer);
            owner.EmitTypedRegister(3, ProperListTypeBits);
            EmitOwnedRecordHeap(ConsHeapWords * direct.Length, 3);
            owner.MoveToX0(XRegisterTag, 1);
            for (int index = direct.Length - 1; index >= 0; index--)
            {
                EmitBranchCons(() => owner.LiteralOperand(direct[index]), 2, index == 0 ? 1 : 2);
            }

            var at = location;
            owner.EmitArithmeticLine(pair.SourceLine, ref at);
            owner.Op(TailExternalCall, BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.Append, 2));

            Mark(longer);
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(1, 0);
            at = EmitBranchCall(recur, location);
            EmitAppendPrefixInX1(recursive);
            ReloadOutgoingY(0, 0);
            owner.EmitArithmeticLine(many.SourceLine, ref at);
            EmitAppendTail(1);
            Mark(one);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
            Mark(none);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool ReturnsReversedList(Expr expression)
        {
            // Every finite successful path must exit via lists:reverse/1.
            // A reverse/2 with an arbitrary second argument can be improper.
            if (IsReverse(expression))
            {
                return true;
            }

            if (expression is not Expr.Call { Module: null, DynamicRemote: false } call
                || owner.IsDeclaredNative((call.Function, call.Arguments.Count))
                || !localFunctions.TryGetValue((call.Function, call.Arguments.Count), out var target)
                || target.IsInlineFailure || !target.Clauses.Any(clause => IsReverse(clause.Body)))
            {
                return false;
            }

            return target.Clauses.All(clause => IsReverse(clause.Body)
                || clause.Body is Expr.Call { Module: null, DynamicRemote: false } self
                    && self.Function == target.Name && self.Arguments.Count == target.Arity);

            static bool IsReverse(Expr source) => source is Expr.Call
            {
                Module: ListModuleNames.Module, Function: ListModuleNames.Reverse,
                DynamicRemote: false, Arguments.Count: 1
            };
        }

        private static Expr.Call? ReadUnconditionalRecovery(Expr.Try region) =>
            region is
            {
                After: null,
                Catches: [
                {
                    Guard: null, Patterns: [Pattern.Tuple { Items: [var kind, var reason, var stack] }],
                    Body: Expr.Call recovery
                }]
            } && IsWildcard(kind) && IsWildcard(reason) && IsWildcard(stack) ? recovery : null;

        // Only parameters used by the handler must survive the protected
        // call. The exception reason can reuse the tag after try_case.
        private bool TryEmitProtectedStackReport(FunctionDefinition function)
        {
            if (function.Arity >= FirstReservedXRegister || function.Clauses is not [
                {
                    Guard: null, Body: Expr.Try
                    {
                        After: null, Clauses.Count: 0, Body: Expr.Call { DynamicRemote: false } invoke,
                        Catches: [
                            {
                                Guard: null, Patterns: [Pattern.Tuple
                                {
                                    Items: [Pattern.Literal { Value: Atom kind }, Pattern.Variable reason, Pattern.Variable trace]
                                }],
                                Body: Expr.Call
                                {
                                    DynamicRemote: false, Module: not null, Arguments: [Expr.Tuple
                                    {
                                        Items: [Expr.Variable error, Expr.Variable context, Expr.Variable stack]
                                    }]
                                } report
                            }]
                    }
                } clause]
                || !HasUnconditionalParameters(clause)
                || !DistinctBindings(reason, trace) || reason.Name != error.Name || trace.Name != stack.Name
                || invoke.Arguments.Count != function.Arity || !TryResolveOrdinaryCallTarget(invoke, out _))
            {
                return false;
            }

            var parameters = clause.Patterns.OfType<Pattern.Variable>().ToArray();
            if (parameters.Length != function.Arity || !DistinctBindings(parameters)
                || parameters.Any(p => p.Name == reason.Name || p.Name == trace.Name))
            {
                return false;
            }

            int retained = Array.FindIndex(parameters, p => p.Name == context.Name);
            if (retained < 0)
            {
                return false;
            }

            var moves = new List<(int Destination, int Source)>();
            var used = new HashSet<int>();
            for (int i = 0; i < invoke.Arguments.Count; i++)
            {
                if (invoke.Arguments[i] is not Expr.Variable read)
                {
                    return false;
                }

                int source = Array.FindIndex(parameters, p => p.Name == read.Name);
                if (source < 0 || !used.Add(source))
                {
                    return false;
                }

                if (source != i)
                {
                    moves.Add((i, source));
                }
            }

            int handler = Label();
            int propagate = Label();
            EmitFrameAllocation(function.Arity, 2);
            SaveOutgoingX(retained, 0);
            owner.Op(TryEnter, YRegisterTag, 1);
            owner.Operand(LabelTag, handler);
            owner.EmitArgumentMoves(moves, []);
            EmitBranchCall(invoke, location);
            owner.Op(TryEnd, YRegisterTag, 1);
            owner.EmitFrameReturn(2);

            Mark(handler);
            owner.Op(TryCase, YRegisterTag, 1);
            SaveOutgoingX(1, 1);
            owner.EmitAtomTest(
                0,
                kind.Name,
                propagate,
                AtomTypeBits
            );
            owner.MoveToX0(XRegisterTag, 2);
            owner.instructions.WriteByte(BuildStacktrace);
            EmitOwnedRecordHeap(4, 1);
            owner.EmitTupleHeader(XRegisterTag, 3, 0);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            EmitBranchTail(report, 2, location);
            EmitUncaughtException(propagate);

            return true;
        }

        private bool TryEmitProtectedListApply(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [Pattern.List { Items: [Pattern.Variable head], Tail: Pattern.Variable rest }],
                    Body: Expr.Try
                    {
                        After: null,
                        Body: Expr.Call { Function: AutoImportNames.Apply, DynamicRemote: false } invoke,
                        Clauses: [
                            {
                                Guard: null, Patterns: [Pattern.Variable value],
                                Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom success }, Expr.Variable output] }
                            }],
                        Catches: [
                            {
                                Guard: null, Patterns: [Pattern.Tuple
                                {
                                    Items: [
                                        Pattern.Literal { Value: Atom kind },
                                        Pattern.Tuple { Items: [var key, Pattern.Tuple { Items: [Pattern.Variable reason] }] },
                                        var trace]
                                }],
                                Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom failure }, Expr.Variable problem] }
                            }]
                    }
                }]
                || !DistinctBindings(head, rest, value) || !DistinctBindings(head, rest, reason)
                || !IsWildcard(trace) || value.Name != output.Name || reason.Name != problem.Name
                || !MatchesVariables(invoke.Arguments, head, rest) || invoke.Module is null && entries.ContainsKey((invoke.Function, 2))
                || (invoke.Module ?? owner.ResolveExternalModule(invoke.Function, 2)) != ErlangModuleNames.Module
                || !HasProvenConsEntry(function, 0))
            {
                return false;
            }

            Term? constant = key switch
            {
                Pattern.Literal item => item.Value,
                Pattern.Tuple { Items: [Pattern.Literal tag] } => new TupleTerm([tag.Value]),
                _ => null
            };
            if (constant is null)
            {
                return false;
            }

            int handler = Label();
            int propagate = Label();
            EmitFrameAllocation(1, 1);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.Op(TryEnter, YRegisterTag, 0);
            owner.Operand(LabelTag, handler);
            SwapPairInputs();
            EmitBranchCall(invoke, location);
            owner.Op(TryEnd, YRegisterTag, 0);
            EmitOwnedRecordHeap(3, 1);
            TaggedReturn(success);

            // Failure edges still need the original reason and raw trace.
            // Reuse only the class register until every test has succeeded.
            EmitMatchedExceptionClass(
                handler,
                0,
                kind,
                propagate
            );
            owner.EmitTupleCheck(1, 2, propagate);
            owner.EmitTuplePart(1, 0, 0);
            owner.Op(ExactEqualTest, LabelTag, propagate);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(constant);
            owner.EmitTuplePart(1, 1, 0);
            owner.EmitTupleCheck(0, 1, propagate);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTuplePart(0, 0, 0);
            TaggedReturn(failure);
            EmitUncaughtException(propagate);

            return true;

            void TaggedReturn(Atom tag)
            {
                EmitMessagePair(
                    tag,
                    XRegisterTag,
                    0,
                    0
                );
                owner.EmitFrameReturn(1);
            }
        }

        // A disjunction of type tests on the same parameter has a single
        // successful continuation. No value from before the two calls is
        // needed on the exceptional return.
        private bool TryEmitCheckedProtectedInput(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Pattern.Variable input],
                    Guard: Expr.GuardAlternatives { Items: [Expr.Call first, Expr.Call second] },
                    Body: Expr.Try
                    {
                        After: null, Clauses.Count: 0,
                        Body: Expr.Sequence
                        {
                            Items: [
                                Expr.Match
                            {
                                Pattern: Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable value] },
                                Value: Expr.Call producer
                            } extract,
                                Expr.Match { Pattern: Pattern.Literal expected, Value: Expr.Call consumer } accept]
                        },
                        Catches: [
                            {
                                Guard: null, Patterns: [Pattern.Tuple { Items: [var kind, var reason, var trace] }],
                                Body: var rejected
                            }]
                    }
                }]
                || !DistinctBindings(input, value) || !MatchesVariables(producer.Arguments, input)
                || !MatchesVariables(consumer.Arguments, value) || !TryResolveOrdinaryCallTarget(producer, out _)
                || !TryResolveOrdinaryCallTarget(consumer, out _)
                || !IsWildcard(kind) || !IsWildcard(trace)
                || !IsWildcard(reason) && (reason is not Pattern.Variable name || name.Name == input.Name)
                || !TryFoldSourceConstant(rejected, out var fallback)
                || Predicate(first) is not byte left || Predicate(second) is not byte right || left == right)
            {
                return false;
            }

            int next = Label();
            int enter = Label();
            int caught = Label();
            int mismatch = Label();
            int unpack = Label();
            owner.Op(left, LabelTag, next);
            owner.Operand(XRegisterTag, 0);
            owner.Op(Jump, LabelTag, enter);
            Mark(next);
            owner.Op(right, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            Mark(enter);
            EmitFrameAllocation(1, 1);
            owner.Op(TryEnter, YRegisterTag, 0);
            owner.Operand(LabelTag, caught);
            var at = EmitBranchCall(producer, location);
            owner.EmitRecordTest(
                unpack,
                XRegisterTag,
                0,
                tag,
                2
            );
            owner.EmitTuplePart(0, 1, 0);
            EmitBranchCall(consumer, at);
            EmitColumnComparison(0, expected.Value, mismatch);
            owner.Op(TryEnd, YRegisterTag, 0);
            owner.EmitConstant(expected.Value, 0);
            owner.EmitFrameReturn(1);
            Mark(caught);
            owner.Op(TryCase, YRegisterTag, 0);
            owner.EmitConstant(fallback, 0);
            owner.EmitFrameReturn(1);
            EmitColumnMatchFailure(
                mismatch,
                accept,
                XRegisterTag,
                0
            );
            EmitColumnMatchFailure(
                unpack,
                extract,
                XRegisterTag,
                0
            );

            return true;

            byte? Predicate(Expr.Call guard)
            {
                if (!owner.ResolvesErlangBif(guard) || !MatchesVariables(guard.Arguments, input))
                {
                    return null;
                }

                return guard.Function switch
                {
                    AutoImportNames.IsList => IsList,
                    AutoImportNames.IsBinary => IsBinary,
                    AutoImportNames.IsAtom => IsAtom,
                    AutoImportNames.IsTuple => IsTuple,
                    _ => null
                };
            }
        }

        // A closed fun can be made at the frame allocation. Keep it through
        // the producer, then release its slot before entering the fold.
        private bool TryEmitProtectedCallbackChain(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable input],
                    Body: Expr.Try
                    {
                        After: null, Clauses.Count: 0,
                        Body: Expr.Sequence
                        {
                            Items: [
                                Expr.Match { Pattern: Pattern.Variable binder, Value: Expr.Fun { SelfName: null } callback },
                                Expr.Match
                            {
                                Pattern: Pattern.Variable result,
                                Value: Expr.Call { Arguments: [Expr.Variable supplied, var initial, Expr.Call produce] } combine
                            },
                                Expr.Call finish]
                        },
                        Catches: [
                            {
                                Guard: null, Patterns: [Pattern.Tuple { Items: [var kind, Pattern.Variable reason, var trace] }],
                                Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable error] }
                            }]
                    }
                }]
                || !DistinctBindings(input, binder, result) || !DistinctBindings(input, reason)
                || binder.Name != supplied.Name || error.Name != reason.Name
                || !MatchesVariables(produce.Arguments, input) || !MatchesVariables(finish.Arguments, result)
                || !TryFoldSourceConstant(initial, out var seed)
                || !TryResolveOrdinaryCallTarget(produce, out _) || !TryResolveOrdinaryCallTarget(combine, out _)
                || !TryResolveOrdinaryCallTarget(finish, out _) || !IsWildcard(kind) || !IsWildcard(trace)
                || ClosureCaptures.Capture(callback, new Dictionary<string, Term> { [input.Name] = Nil.Value }).Count != 0)
            {
                return false;
            }

            int handler = Label();
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 2);
            owner.EmitClosureHeap(0, 1, 1);
            owner.EmitSlotKills([0]);
            EmitStackBoundClosure(
                callback,
                new Dictionary<string, int>(StringComparer.Ordinal),
                0,
                YRegisterTag
            );
            owner.Op(TryEnter, YRegisterTag, 1);
            owner.Operand(LabelTag, handler);
            var at = EmitBranchCall(produce, location);
            owner.EmitConstant(seed, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            ReloadOutgoingY(0, 0);
            owner.EmitSlotKills([0]);
            at = EmitBranchCall(combine, at);
            EmitBranchCall(finish, at);
            owner.Op(TryEnd, YRegisterTag, 1);
            owner.EmitFrameReturn(2);

            Mark(handler);
            owner.Op(TryCase, YRegisterTag, 1);
            EmitOwnedRecordHeap(3, 2);
            EmitMessagePair(
                tag,
                XRegisterTag,
                1,
                0
            );
            owner.EmitFrameReturn(2);

            return true;
        }

        private bool TryEmitProtectedZeroApply(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Literal { Value: Atom identity }],
                    Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [] } direct
                },
                {
                    Guard: null, Patterns: [Pattern.Variable receiver],
                    Body: Expr.Try
                    {
                        Body: Expr.Call invoke,
                        Clauses: [
                            {
                                Guard: null, Patterns: [Pattern.Variable rows],
                                Body: Expr.Call { Module: null, DynamicRemote: false } process
                            }]
                    } region
                }]
                || !DistinctBindings(receiver, rows) || !entries.ContainsKey((direct.Function, 0))
                || ReadFixedApply(invoke) is not
                {
                    Module: Expr.Variable module, Function: Expr.Literal { Value: Atom member }, Arguments: []
                }
                || module.Name != receiver.Name || !MatchesVariables(process.Arguments, rows)
                || !entries.TryGetValue((process.Function, 1), out int entry)
                || !localFunctions.TryGetValue((process.Function, 1), out var mapper) || !mapper.IsRecursiveListMapper
                || ReadUnconditionalRecovery(region) is not { Module: not null, DynamicRemote: false, Arguments: [] } recovery
                || !TryResolveOrdinaryCallTarget(recovery, out _))
            {
                return false;
            }

            int dynamicPath = Label();
            int caught = Label();
            owner.Op(ExactEqualTest, LabelTag, dynamicPath);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(identity);
            EmitPreparedTail(direct, location);
            Mark(dynamicPath);
            EmitFrameAllocation(1, 1);
            owner.Op(TryEnter, YRegisterTag, 0);
            owner.Operand(LabelTag, caught);
            owner.EmitConstant(member, 1);
            owner.EmitCallLine(invoke, location);
            owner.Op(DynamicApply, BeamWire.UnsignedTag, 0);
            owner.Op(TryEnd, YRegisterTag, 0);
            // The generated mapper owns its source line and any bad_generator.
            EmitTailLocal(owner.LocalCallTarget(process.Function, 1, entry), 1, 1);
            Mark(caught);
            owner.Op(TryCase, YRegisterTag, 0);
            EmitBranchTail(recovery, 1, location);

            return true;
        }

        private bool TryEmitProtectedUnaryApply(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Literal { Value: Atom identity }, Pattern.Variable selector, Pattern.Variable argument],
                    Body: Expr.Call direct
                },
                {
                    Guard: null, Patterns: [Pattern.Variable receiver, Pattern.Variable method, Pattern.Variable input],
                    Body: Expr.Try
                    {
                        Body: Expr.Call invoke,
                        Clauses: [
                        {
                            Guard: null,
                            Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable value] }],
                            Body: Expr.Call success
                        },
                        {
                            Guard: null, Patterns: [Pattern.Literal { Value: Atom rejected }],
                            Body: Expr.Literal { Value: Atom returned }
                        }]
                    } region
                }]
                || !DistinctBindings(selector, argument)
                || !DistinctBindings(
                    receiver,
                    method,
                    input,
                    value
                )
                || rejected.Name != returned.Name
                || ReadFixedApply(invoke) is not
                {
                    Module: Expr.Variable module, Function: Expr.Variable member, Arguments: [Expr.Variable source]
                }
                || module.Name != receiver.Name || member.Name != method.Name || source.Name != input.Name
                || ReadUnconditionalRecovery(region) is not { } recovery
                || FixedReceiver(direct, selector, argument) is not Atom directModule
                || FixedReceiver(success, method, value) is not Atom successModule
                || FixedReceiver(recovery, method, input) is not Atom recoveryModule)
            {
                return false;
            }

            int dynamicPath = Label();
            int notTuple = Label();
            int caught = Label();
            int unmatched = Label();
            owner.Op(ExactEqualTest, LabelTag, dynamicPath);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(identity);
            EmitFrameAllocation(3, 0);
            owner.MoveToX0(XRegisterTag, 2);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.EmitConstant(directModule, 1);
            ApplyTail(direct, 0);

            Mark(dynamicPath);
            // Only the method and the original argument escape to the handler.
            // The receiver is dead after dynamic apply.
            EmitFrameAllocation(3, 3);
            SaveOutgoingX(2, 0);
            SaveOutgoingX(1, 1);
            owner.Op(TryEnter, YRegisterTag, 2);
            owner.Operand(LabelTag, caught);
            owner.Op(Swap, XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.EmitCallLine(invoke, location);
            owner.Op(DynamicApply, BeamWire.UnsignedTag, 1);
            owner.Op(TryEnd, YRegisterTag, 2);

            owner.Op(IsTuple, LabelTag, notTuple);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsTaggedTuple, LabelTag, unmatched);
            owner.EmitTypedRegister(0, TupleTypeBits);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.LiteralOperand(tag);
            owner.EmitTuplePart(0, 1, 0);
            ReloadOutgoingY(1, 2);
            owner.EmitConstant(successModule, 1);
            ApplyTail(success, 3);
            Mark(notTuple);
            owner.Op(ExactEqualTest, LabelTag, unmatched);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(rejected);
            owner.EmitFrameReturn(3);

            Mark(caught);
            owner.Op(TryCase, YRegisterTag, 2);
            owner.EmitConstant(recoveryModule, 1);
            ReloadOutgoingY(1, 2);
            ReloadOutgoingY(0, 0);
            ApplyTail(recovery, 3);

            Mark(unmatched);
            owner.EmitLine(CallLocation(invoke, location));
            owner.Op(TryCaseEnd, XRegisterTag, 0);

            return true;

            Atom? FixedReceiver(Expr.Call call, Pattern.Variable expectedMethod, Pattern.Variable expectedArgument) =>
                ReadFixedApply(call) is
                {
                    Module: Expr.Literal { Value: Atom target }, Function: Expr.Variable operation,
                    Arguments: [Expr.Variable payload]
                } && operation.Name == expectedMethod.Name && payload.Name == expectedArgument.Name ? target : null;

            void ApplyTail(Expr.Call call, int slots)
            {
                owner.EmitCallLine(call, location);
                owner.Op(TailDynamicApply, BeamWire.UnsignedTag, 1);
                owner.Operand(BeamWire.UnsignedTag, slots);
            }
        }

        private sealed record ArgumentError(Expr.Call Call, Term? Reason, Term Options);

        // An explicitly inlined wrapper can leave a fresh binding for the
        // argument list. Only elide it if the list reconstructs the entry
        // values in order and the options and fixed reason are constants.
        private ArgumentError? ReadArgumentError(
            Clause row,
            Expr expression,
            Erlang.Pattern.Variable? caught = null
        )
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            Expr.List? list = null;
            string? temporary = null;
            if (expression is Expr.Sequence
                {
                    Items: [
                Expr.Match { Pattern: Erlang.Pattern.Variable binding, Value: Expr.List args }, var tail
            ]
                })
            {
                list = args;
                temporary = binding.Name;
                expression = tail;
            }

            if (expression is not Expr.Call
                {
                    Function: AutoImportNames.Error, Arguments: [var reason, var actual, var metadata]
                } call || !owner.ResolvesErlangBif(call) || !TryFoldSourceConstant(metadata, out var options))
            {
                return null;
            }

            if (list is null)
            {
                list = actual as Expr.List;
            }
            else if (actual is not Expr.Variable use || use.Name != temporary || temporary == VariableScopeNames.Wildcard)
            {
                return null;
            }

            if (list is not { Tail: null } || list.Items.Count != row.Patterns.Count)
            {
                return null;
            }

            for (int i = 0; i < list.Items.Count; i++)
            {
                if (row.Patterns[i] is Erlang.Pattern.Tuple { Items: [var left, var right] })
                {
                    if (list.Items[i] is not Expr.Tuple { Items: [var a, var b] }
                        || !Matches(left, a) || !Matches(right, b))
                    {
                        return null;
                    }
                }
                else if (!Matches(row.Patterns[i], list.Items[i]))
                {
                    return null;
                }
            }

            if (caught is not null)
            {
                return Matches(caught, reason) ? new ArgumentError(call, null, options) : null;
            }

            return TryFoldSourceConstant(reason, out var value) ? new ArgumentError(call, value, options) : null;

            bool Matches(Erlang.Pattern pattern, Expr item) =>
                pattern is Erlang.Pattern.Variable variable && !IsWildcard(variable)
                && item is Expr.Variable input && input.Name == variable.Name
                && variable.Name != temporary && names.Add(variable.Name);
        }

        private ArgumentError? ReadArgumentFallback(Clause row) =>
            row.Guard is null && row.Patterns.All(p => p is Erlang.Pattern.Variable)
                ? ReadArgumentError(row, row.Body)
                : null;

        private sealed record SignedSliceArm(
            Expr.Call Call,
            Expr.Binary First,
            Integer? Increment,
            Action<int> Error
        );

        private bool TryEmitSignedSlices(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 3 || function.Clauses is not [
                { Guard: Expr.GuardAlternatives { Items: var tests } } invalid,
                {
                    Patterns: [Erlang.Pattern.Variable source, Erlang.Pattern.Variable start, Erlang.Pattern.Literal { Value: Integer zero }],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.AndAlso,
                        Left: Expr.Binary
                        {
                            Operator: ErlangOperators.GreaterOrEqual, Left: Expr.Variable lower,
                            Right: Expr.Literal { Value: Integer minimum }
                        },
                        Right: Expr.Binary
                        {
                            Operator: ErlangOperators.LessOrEqual, Left: Expr.Variable upper,
                            Right: Expr.Call { Function: AutoImportNames.ByteSize } measure
                        }
                    }
                } empty,
                var backwards,
                var forwards,
                var fallback
            ] || tests.Count != function.Arity || !zero.Value.IsZero || !minimum.Value.IsZero
                || !DistinctBindings(source, start) || start.Name != lower.Name || start.Name != upper.Name
                || !owner.ResolvesErlangBif(measure) || !MatchesVariables(measure.Arguments, source)
                || !IsNilExpression(empty.Body)
                || ReadArgumentFallback(invalid with { Guard = null }) is not { } reject
                || ReadArgumentFallback(fallback) is not { } bad
                || ReadSignedSliceArm(backwards, true) is not { } negative
                || ReadSignedSliceArm(forwards, false) is not { } positive)
            {
                return false;
            }

            string[] checks = [AutoImportNames.IsBinary, AutoImportNames.IsInteger, AutoImportNames.IsInteger];
            for (int index = 0; index < checks.Length; index++)
            {
                if (tests[index] is not Expr.Unary { Operator: ErlangOperators.Not, Operand: var check }
                    || invalid.Patterns[index] is not Erlang.Pattern.Variable input
                    || !IsUnaryEntryTest(check, checks[index], input))
                {
                    return false;
                }
            }

            int failed = Label();
            int valid = Label();
            int nonzero = Label();
            int negativeHandler = Label();
            int next = Label();
            int positiveHandler = Label();
            int propagate = Label();
            int unmatched = Label();

            // The three guard BIFs cannot fail or observe effects. Their
            // negations are boolean values, with a shared rejecting exit.
            for (int i = 0; i < checks.Length; i++)
            {
                int register = i + checks.Length;
                owner.Op(BifOne, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, checks[i], 1));
                owner.Operand(XRegisterTag, i);
                owner.Operand(XRegisterTag, register);
                owner.Op(BifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.ExactEqual, 2));
                owner.EmitTypedRegister(register, AtomTypeBits);
                owner.LiteralOperand(Term.A(ErlangBooleanAtoms.False));
                owner.Operand(XRegisterTag, register);
            }

            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.Or, 2));
            owner.EmitTypedRegister(4, AtomTypeBits);
            owner.EmitTypedRegister(5, AtomTypeBits);
            owner.Operand(XRegisterTag, 4);
            owner.EmitAtomTest(
                3,
                ErlangBooleanAtoms.False,
                failed,
                AtomTypeBits
            );
            owner.EmitAtomTest(
                4,
                ErlangBooleanAtoms.True,
                valid,
                AtomTypeBits
            );
            Mark(failed);
            EmitArgumentError(reject, function.Arity, null);

            Mark(valid);
            owner.Op(ExactEqualTest, LabelTag, nonzero);
            owner.Operand(XRegisterTag, 2);
            owner.LiteralOperand(zero);
            owner.Op(IsGreaterOrEqual, LabelTag, nonzero);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(minimum);
            EmitSizeInstruction(measure.Function, nonzero, 3);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 3);
            owner.Op(IsGreaterOrEqual, LabelTag, nonzero);
            owner.EmitTypedRegister(
                3,
                IntegerTypeBits,
                0,
                MaximumBitSize
            );
            owner.EmitTypedRegister(1, AnyTypeBits, lower: 0);
            owner.EmitLiteralReturn(Nil.Value);

            Mark(nonzero);
            owner.Op(IsLess, LabelTag, next);
            owner.Operand(XRegisterTag, 2);
            owner.LiteralOperand(zero);
            EmitSignedSliceArm(negative, negativeHandler, propagate);
            Mark(next);
            owner.Op(IsLess, LabelTag, unmatched);
            owner.LiteralOperand(zero);
            owner.EmitTypedRegister(2, AnyTypeBits, lower: 0);
            EmitSignedSliceArm(positive, positiveHandler, propagate);

            Mark(propagate);
            owner.Op(Raise, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            Mark(unmatched);
            EmitArgumentError(bad, function.Arity, null);

            return true;
        }

        private SignedSliceArm? ReadSignedSliceArm(Clause row, bool backwards)
        {
            if (row is not
                {
                    Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable offset, Erlang.Pattern.Variable length],
                    Guard: Expr.Binary { Operator: var op, Left: Expr.Variable count, Right: Expr.Literal { Value: Integer boundary } },
                    Body: Expr.Try
                    {
                        After: null, Clauses.Count: 0, Catches: [var handler],
                        Body: Expr.Call
                        {
                            DynamicRemote: false, Arguments: [Expr.Variable subject,
                        Expr.Binary { Operator: ErlangOperators.Plus, Left: Expr.Variable start, Right: var increment } first,
                        var last
                    ]
                        } call
                    }
                } || !DistinctBindings(input, offset, length) || !boundary.Value.IsZero || count.Name != length.Name
                || op != (backwards ? ErlangOperators.Less : ErlangOperators.Greater)
                || subject.Name != input.Name || start.Name != offset.Name
                || !TryResolveOrdinaryCallTarget(call, out _) && !(call.Function == AutoImportNames.BinaryToList
                    && owner.ResolvesErlangBif(call))
                || ReadArgumentErrorArm(handler, [input, offset, length], false) is not { } error)
            {
                return null;
            }

            if (backwards)
            {
                if (increment is not Expr.Variable delta || delta.Name != length.Name
                    || last is not Expr.Unary { Operator: ErlangOperators.Minus, Operand: Expr.Variable negated }
                    || negated.Name != length.Name)
                {
                    return null;
                }

                return new SignedSliceArm(
                    call,
                    first,
                    null,
                    error
                );
            }

            if (increment is not Expr.Literal { Value: Integer amount }
                || last is not Expr.Binary
                {
                    Operator: ErlangOperators.Plus,
                    Left: Expr.Variable position, Right: Expr.Variable size
                }
                || position.Name != offset.Name || size.Name != length.Name)
            {
                return null;
            }

            return new SignedSliceArm(
                call,
                first,
                amount,
                error
            );
        }

        private void EmitSignedSliceArm(SignedSliceArm arm, int handler, int propagate)
        {
            const int token = 3;
            const int frame = token + 1;
            EmitBranchFrame(token, 0, 1);
            owner.Op(TryEnter, YRegisterTag, token);
            owner.Operand(LabelTag, handler);
            var at = location;
            owner.EmitArithmeticLine(arm.First.SourceLine, ref at);
            EmitCheckedArithmetic(ErlangOperators.Plus, token);
            owner.Operand(XRegisterTag, 1);
            if (arm.Increment is null)
            {
                owner.EmitTypedRegister(2, NumberTypeBits, upper: 0);
                owner.Operand(XRegisterTag, 0);
                owner.Op(GcBifOne, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, token);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.Minus, 1));
                owner.EmitTypedRegister(2, NumberTypeBits, upper: 0);
            }
            else
            {
                owner.LiteralOperand(arm.Increment);
                owner.Operand(XRegisterTag, 0);
                EmitCheckedArithmetic(ErlangOperators.Plus, token);
                owner.EmitTypedRegister(1, NumberTypeBits);
                owner.EmitTypedRegister(2, AnyTypeBits, lower: 0);
            }

            owner.Operand(XRegisterTag, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(2, 0);
            EmitBranchCall(arm.Call, location);
            owner.Op(TryEnd, YRegisterTag, token);
            owner.EmitFrameReturn(frame);

            Mark(handler);
            owner.Op(TryCase, YRegisterTag, token);
            owner.EmitAtomTest(
                0,
                ErlangExceptionClasses.Error,
                propagate,
                AtomTypeBits
            );
            arm.Error(propagate);
        }

        private bool TryEmitProtectedArguments(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function)
                || function.Arity is < 1 or > 3 || function.Clauses.Count != 2
                || function.Clauses[0] is not
                {
                    Body: Expr.Try
                    {
                        After: null, Clauses.Count: 0, Body: Expr.Call invoke, Catches: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                            Erlang.Pattern.Literal { Value: Atom kind }, var reason, var trace
                        ]
                            }], Body: var recovery
                        }]
                    }
                } row || !IsEffectWildcard(trace) || reason is not (Erlang.Pattern.Variable or Erlang.Pattern.Literal)
                || !TryResolveOrdinaryCallTarget(invoke, out _)
                || ReadArgumentError(row, recovery, reason as Erlang.Pattern.Variable) is not { } error)
            {
                return false;
            }

            int arity = function.Arity;
            int frame = arity + 1;
            bool spread = row.Patterns is [Erlang.Pattern.Variable, Erlang.Pattern.Tuple
            {
                Items: [
                Erlang.Pattern.Variable, Erlang.Pattern.Variable
            ]
            }];
            if (!spread && row.Patterns.Any(p => p is not Erlang.Pattern.Variable))
            {
                return false;
            }

            var inputs = row.Patterns.SelectMany(p => p is Erlang.Pattern.Tuple pair ? pair.Items : new[] { p })
                .Cast<Erlang.Pattern.Variable>().ToArray();
            if (!MatchesVariables(invoke.Arguments.Take(inputs.Length).ToArray(), inputs)
                || ReadConstantArguments(invoke.Arguments.Skip(inputs.Length)) is not { } constants)
            {
                return false;
            }

            if (!spread && row.Guard is null || ReadArgumentFallback(function.Clauses[1]) is not { } fallback)
            {
                return false;
            }

            Integer? divisor = null;
            Integer? expected = null;
            if (row.Guard is not null)
            {
                if (arity != 1 || row.Guard is not Expr.Binary
                    {
                        Operator: ErlangOperators.ExactEqual,
                        Left: Expr.Binary
                        {
                            Operator: ErlangOperators.Remainder,
                            Left: Expr.Call { Function: AutoImportNames.ByteSize } size,
                            Right: Expr.Literal { Value: Integer modulus }
                        },
                        Right: Expr.Literal { Value: Integer target }
                    } || !owner.ResolvesErlangBif(size) || !MatchesVariables(size.Arguments, inputs)
                    || modulus.Value <= 0 || modulus.Value > int.MaxValue)
                {
                    return false;
                }

                divisor = modulus;
                expected = target;
            }

            int handler = Label();
            int propagate = Label();
            int rejected = Label();
            if (spread)
            {
                owner.EmitTupleCheck(1, 2, rejected);
                owner.EmitTuplePart(1, 0, 2);
                owner.EmitTuplePart(1, 1, 3);
            }
            else if (divisor is not null)
            {
                EmitSizeInstruction(AutoImportNames.ByteSize, rejected, 1);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                EmitCheckedArithmetic(ErlangOperators.Remainder, 2);
                owner.EmitTypedRegister(
                    1,
                    IntegerTypeBits,
                    0,
                    MaximumBitSize
                );
                owner.LiteralOperand(divisor);
                owner.Operand(XRegisterTag, 1);
                owner.Op(ExactEqualTest, LabelTag, rejected);
                owner.EmitTypedRegister(
                    1,
                    IntegerTypeBits,
                    0,
                    (long)divisor.Value - 1
                );
                owner.LiteralOperand(expected!);
            }

            EmitFrameAllocation(spread ? arity + 2 : arity, frame);
            for (int slot = 0; slot < arity; slot++)
            {
                SaveOutgoingX(arity - slot - 1, slot);
            }

            owner.Op(TryEnter, YRegisterTag, arity);
            owner.Operand(LabelTag, handler);
            if (spread)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    1
                );
                owner.MoveRegister(
                    XRegisterTag,
                    3,
                    XRegisterTag,
                    2
                );
            }

            for (int index = 0; index < constants.Length; index++)
            {
                owner.EmitConstant(constants[index], inputs.Length + index);
            }

            EmitBranchCall(invoke, location);
            owner.Op(TryEnd, YRegisterTag, arity);
            owner.EmitFrameReturn(frame);
            Mark(handler);
            owner.Op(TryCase, YRegisterTag, arity);
            owner.Op(ExactEqualTest, LabelTag, propagate);
            owner.EmitTypedRegister(0, AtomTypeBits);
            owner.LiteralOperand(kind);
            if (reason is Erlang.Pattern.Literal literal)
            {
                owner.Op(ExactEqualTest, LabelTag, propagate);
                owner.Operand(XRegisterTag, 1);
                owner.LiteralOperand(literal.Value);
            }

            EmitArgumentError(error, arity, frame);
            Mark(propagate);
            owner.Op(Raise, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            Mark(rejected);
            EmitArgumentError(fallback, arity, null);

            return true;
        }

        private bool TryEmitGuardedArgumentModes(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 2 || function.Clauses.Count < 3
                || ReadArgumentFallback(function.Clauses[^1]) is not { } error)
            {
                return false;
            }

            var keys = new HashSet<Atom>();
            var cases = new List<(Atom Key, Term Value, int Entry)>();
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (row.Patterns is not [Erlang.Pattern.Variable input, Erlang.Pattern.Literal { Value: Atom key }]
                    || !keys.Add(key) || IsWildcard(input) || !IsUnaryEntryTest(row.Guard, AutoImportNames.IsBinary, input)
                    || row.Body is not Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [
                        Expr.Variable arg, var option
                    ]
                    } call || input.Name != arg.Name || !TryFoldSourceConstant(option, out var value)
                    || !entries.TryGetValue((call.Function, 2), out int entry))
                {
                    return false;
                }

                cases.Add((key, value, owner.LocalCallTarget(call.Function, 2, entry)));
            }

            var targets = cases.Select(item => (item.Key, item.Value, item.Entry, Target: Label())).ToArray();
            int failed = Label();
            EmitAtomMatrixSelection(
                1,
                failed,
                targets.OrderBy(item => item.Key, AtomDispatchOrder).Select(item => (item.Key, item.Target))
            );
            foreach (var branch in targets)
            {
                Mark(branch.Target);
                owner.Op(IsBinary, LabelTag, failed);
                owner.Operand(XRegisterTag, 0);
                owner.EmitConstant(branch.Value, 1);
                EmitTailLocal(branch.Entry, 2, null);
            }

            Mark(failed);
            EmitArgumentError(error, function.Arity, null);

            return true;
        }

        private void EmitArgumentError(
            ArgumentError error,
            int arity,
            int? frame,
            int firstSlot = 0
        )
        {
            // beam_ssa_codegen builds the list backwards. A live reason occupies
            // X1 until the final call, so use dead X0 and break the move cycle.
            bool forward = error.Reason is null;
            int live = forward ? 2 : frame.HasValue ? 0 : arity;
            EmitOwnedRecordHeap(ConsHeapWords * arity, live);
            int? tailTag = null;
            int tail = 0;
            for (int slot = 0; slot < arity; slot++)
            {
                int index = arity - slot - 1;
                int destination = forward ? 0 : frame.HasValue ? (index == 0 ? 1 : 0) : Math.Max(1, index);
                EmitFormatCons(
                    frame.HasValue ? YRegisterTag : XRegisterTag,
                    frame.HasValue ? firstSlot + slot : index,
                    tailTag,
                    tail,
                    destination
                );
                tailTag = XRegisterTag;
                tail = destination;
            }

            owner.EmitConstant(error.Options, 2);
            if (forward)
            {
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
            }
            else
            {
                owner.EmitConstant(error.Reason!, 0);
            }

            if (frame.HasValue)
            {
                EmitBranchTail(error.Call, frame.Value, location);

                return;
            }

            owner.EmitCallLine(error.Call, location);
            int count = error.Call.Arguments.Count;
            owner.Op(TailExternalCall, BeamWire.UnsignedTag, count);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, error.Call.Function, count));
        }

        private bool TryEmitProtectedArgumentError(FunctionDefinition function)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled || owner.OnLoadFunction is not null
                || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                {
                    Guard: null,
                    Body: Expr.Try { Clauses: [], After: null, Catches.Count: 1 or 2 } attempt
                } clause]
                || !HasUnconditionalParameters(clause) || clause.Patterns.Count == 0 || function.Arity >= FirstReservedXRegister)
            {
                return false;
            }

            var arguments = clause.Patterns.Cast<Pattern.Variable>().ToArray();
            if (!DistinctBindings(arguments)
                || ReadProtectedArgumentCalls(attempt.Body, arguments) is not { } emitBody
                || ReadArgumentErrorArm(attempt.Catches[^1], arguments, false) is not { } emitError)
            {
                return false;
            }

            Action<int>? emitThrow = null;
            if (attempt.Catches.Count == 2)
            {
                emitThrow = ReadArgumentErrorArm(attempt.Catches[0], arguments, true);
                if (emitThrow is null)
                {
                    return false;
                }
            }

            // The original arguments survive all calls. No result of the protected body crosses the exceptional edge.
            int token = arguments.Length;
            int frame = token + 1;
            int handler = Label();
            int onThrow = emitThrow is null ? 0 : Label();
            int onError = emitThrow is null ? 0 : Label();
            int rethrow = Label();
            EmitBranchFrame(arguments.Length, 0, 1);
            owner.Op(TryEnter, YRegisterTag, token);
            owner.Operand(LabelTag, handler);
            emitBody();
            owner.Op(TryEnd, YRegisterTag, token);
            owner.EmitFrameReturn(frame);

            Mark(handler);
            owner.Op(TryCase, YRegisterTag, token);
            if (emitThrow is null)
            {
                owner.EmitAtomTest(
                    0,
                    ErlangExceptionClasses.Error,
                    rethrow,
                    AtomTypeBits
                );
            }
            else
            {
                owner.instructions.WriteByte(SelectValue);
                owner.EmitTypedRegister(0, AtomTypeBits);
                owner.Operand(LabelTag, rethrow);
                owner.instructions.WriteByte(ExtendedListOperand);
                owner.Operand(BeamWire.UnsignedTag, 4);
                owner.LiteralOperand(Term.A(ErlangExceptionClasses.Error));
                owner.Operand(LabelTag, onError);
                owner.LiteralOperand(Term.A(ErlangExceptionClasses.Throw));
                owner.Operand(LabelTag, onThrow);
                Mark(onThrow);
                emitThrow(rethrow);
                Mark(onError);
            }

            emitError(rethrow);
            Mark(rethrow);
            owner.Op(Raise, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);

            return true;
        }

        private Action? ReadProtectedArgumentCalls(Expr body, Pattern.Variable[] arguments)
        {
            int arity = arguments.Length;
            if (body is Expr.Call direct && TryResolveOrdinaryCallTarget(direct, out _)
                && MatchesVariables(direct.Arguments.Take(arity).ToArray(), arguments)
                && ReadConstantArguments(direct.Arguments.Skip(arity)) is { } constants)
            {
                return () =>
                {
                    for (int i = 0; i < constants.Length; i++)
                    {
                        owner.EmitConstant(constants[i], arity + i);
                    }

                    EmitBranchCall(direct, location);
                };
            }

            if (body is Expr.Call call && call.Arguments.Count == arity && TryResolveOrdinaryCallTarget(call, out _)
                && call.Arguments[^1] is Expr.Unary { Operator: ErlangOperators.Minus or ErlangOperators.BitwiseNot, Operand: Expr.Variable input } unary
                && input.Name == arguments[^1].Name)
            {
                for (int index = 0; index < arity - 1; index++)
                {
                    if (call.Arguments[index] is not Expr.Variable forwarded || forwarded.Name != arguments[index].Name)
                    {
                        return null;
                    }
                }

                return () =>
                {
                    // The new final operand can overwrite its old X register. The unmodified value is in Y0.
                    var at = location;
                    owner.EmitArithmeticLine(unary.SourceLine, ref at);
                    owner.Op(GcBifOne, LabelTag, 0);
                    owner.Operand(BeamWire.UnsignedTag, arity);
                    owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, unary.Operator, 1));
                    owner.Operand(XRegisterTag, arity - 1);
                    owner.Operand(XRegisterTag, arity - 1);
                    EmitBranchCall(call, at);
                };
            }

            if (arity != 2 || body is not Expr.Sequence
                {
                    Items: [
                        Expr.Match
                    {
                        Pattern: Pattern.Variable temporary,
                        Value: Expr.Call { Arguments: [Expr.Variable parameter, var seed] } prepare
                    },
                        Expr.Call { Arguments: [Expr.Variable original, Expr.Variable prepared] } consume]
                }
                || !DistinctBindings(arguments[0], arguments[1], temporary)
                || parameter.Name != arguments[1].Name || original.Name != arguments[0].Name || prepared.Name != temporary.Name
                || !AttributeLiteral.TryNormalizeConstant(seed, out Term initial)
                || !TryResolveOrdinaryCallTarget(prepare, out _) || !TryResolveOrdinaryCallTarget(consume, out _))
            {
                return null;
            }

            return () =>
            {
                owner.MoveToX0(XRegisterTag, 1);
                owner.EmitConstant(initial, 1);
                var at = EmitBranchCall(prepare, location);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(1, 0);
                EmitBranchCall(consume, at);
            };
        }

        private Action<int>? ReadArgumentErrorArm(Clause handler, Pattern.Variable[] arguments, bool catchesLiteral)
        {
            if (handler is not
                {
                    Guard: null,
                    Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom kind }, var reason, var stack] }],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Pattern.Variable temporary, Value: var value },
                            Expr.Call
                        {
                            DynamicRemote: false, Module: null or ErlangModuleNames.Module, Function: AutoImportNames.Error,
                            Arguments: [var reported, var supplied, var info]
                        } fail]
                    }
                }
                || !IsWildcard(stack) || !owner.ResolvesErlangBif(fail)
                || temporary.Name == VariableScopeNames.Wildcard || arguments.Any(argument => argument.Name == temporary.Name))
            {
                return null;
            }

            Expr sourceList;
            Expr sourceInfo;
            Atom? matched = null;
            Term? replacement = null;
            if (catchesLiteral)
            {
                if (kind.Name != ErlangExceptionClasses.Throw || reason is not Pattern.Literal { Value: Atom tag }
                    || info is not Expr.Variable details || details.Name != temporary.Name
                    || reported is not Expr.Literal literal)
                {
                    return null;
                }

                matched = tag;
                replacement = literal.Value;
                sourceList = supplied;
                sourceInfo = value;
            }
            else
            {
                // Inlining binds nonconstant arguments once. Retain the source location on the inlined error/3.
                if (kind.Name != ErlangExceptionClasses.Error || reason is not Pattern.Variable caught
                    || !DistinctBindings(caught, temporary) || arguments.Any(argument => argument.Name == caught.Name)
                    || reported is not Expr.Variable preserved || preserved.Name != caught.Name
                    || supplied is not Expr.Variable list || list.Name != temporary.Name)
                {
                    return null;
                }

                sourceList = value;
                sourceInfo = info;
            }

            if (sourceList is not Expr.List { Tail: null } items || items.Items.Count != arguments.Length
                || !AttributeLiteral.TryNormalizeConstant(sourceInfo, out Term metadata))
            {
                return null;
            }

            for (int index = 0; index < arguments.Length; index++)
            {
                if (items.Items[index] is not Expr.Variable item || item.Name != arguments[index].Name)
                {
                    return null;
                }
            }

            return rethrow =>
            {
                if (matched is not null)
                {
                    owner.EmitAtomTest(1, matched.Name, rethrow);
                }

                EmitArgumentError(new ArgumentError(fail, replacement, metadata), arguments.Length, arguments.Length + 1);
            };
        }

        private bool TryEmitClosedAtomForwarder(FunctionDefinition function)
        {
            if (CanEmitClosedTryTuple(function) && function.Arity == 2 && function.Clauses.Count >= 3
                && function.Clauses[0].Patterns[0] is Pattern.Literal { Value: Atom }
                && function.Clauses[0].Body is Expr.Call { Arguments.Count: 1 }
                && ReadForwardedAtomDomain(function, 0) is { } incoming && incoming.Count == function.Clauses.Count)
            {
                var arms = new Dictionary<Atom, int>();
                foreach (var row in function.Clauses)
                {
                    if (row is not
                        {
                            Guard: null, Patterns: [Pattern.Literal { Value: Atom key }, Pattern.Variable data],
                            Body: Expr.Call target
                        } || !DistinctBindings(data) || !MatchesVariables(target.Arguments, data)
                        || !HasOrdinaryClosedTryTarget(target) || !incoming.Contains(key)
                        || !arms.TryAdd(key, entries[(target.Function, 1)]))
                    {
                        return false;
                    }
                }

                // Every caller passes one of these atoms. The last emitted
                // branch replaces the unreachable function_clause edge.
                var keys = arms.OrderByDescending(p => p.Key, MapKeyOrder)
                    .Select(p => (p.Key, Entry: p.Value, Target: Label())).ToArray();
                owner.EmitMembershipSelect(
                    0,
                    keys[^1].Target,
                    keys.SkipLast(1).Reverse().Select(p => ((Term)p.Key, p.Target)),
                    AtomTypeBits
                );
                foreach (var arm in keys)
                {
                    Mark(arm.Target);
                    owner.MoveToX0(XRegisterTag, 1);
                    EmitTailLocal(arm.Entry, arity: 1, frame: null);
                }

                return true;
            }

            if (!CanEmitClosedTryTuple(function) || function.Clauses is not
                [
                {
                    Guard: null, Patterns: [Pattern.Literal { Value: Atom selector }, Pattern.Variable input],
                    Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable value] } call
                }
                ]
                || !DistinctBindings(input) || value.Name != input.Name
                || !HasOrdinaryClosedTryTarget(call) || !selector.Equals(ReadClosedForwardedAtom(function, 0)))
            {
                return false;
            }

            owner.MoveToX0(XRegisterTag, 1);
            owner.Op(TailLocalCall, BeamWire.UnsignedTag, 1);
            owner.Operand(LabelTag, entries[(call.Function, 1)]);

            return true;
        }

        private bool TryEmitClosedTryTupleDispatch(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not
                [
                {
                    Guard: null, Patterns: [Pattern.Variable selector, Pattern.Variable input, Pattern.Variable option],
                    Body: Expr.Sequence
                    {
                        Items:
                            [
                                Expr.Match
                            {
                                Pattern: Pattern.Tuple { Items: [Pattern.Variable projected, Pattern.Variable discarded] },
                                Value: Expr.Call
                                {
                                    Module: null, DynamicRemote: false, Arguments: [Expr.Variable chosen, Expr.Variable data]
                                } producer
                            } match,
                                Expr.Try
                            {
                                Clauses.Count: 0, After: null, Catches: [var caught],
                                Body: Expr.Tuple
                                {
                                    Items:
                                        [
                                            Expr.Literal { Value: Atom success },
                                            Expr.Call
                                        {
                                            Module: null, DynamicRemote: false,
                                            Arguments: [Expr.Variable kind, Expr.Variable value]
                                        } dispatch
                                        ]
                                }
                            }
                            ]
                    }
                }
                ]
                || !DistinctBindings(
                    selector,
                    input,
                    option,
                    projected,
                    discarded
                )
                || input.Name != data.Name || option.Name != chosen.Name
                || selector.Name != kind.Name || projected.Name != value.Name
                || !HasOrdinaryClosedTryTarget(producer) || !HasOrdinaryClosedTryTarget(dispatch)
                || ReadForwardedAtomDomain(function, 0) is not { Count: > 0 } selectors
                || ReadClosedTupleOrAtomFailure(producer) is not Atom matchFailure
                || !ReadClosedTryCatch(caught, [selector, input, option, projected, discarded], out var tags))
            {
                return false;
            }

            var continuation = ReserveTaggedTryContinuation();
            int badmatch = Label();

            int token = selectors.Count == 1 ? 0 : 1;
            EmitFrameAllocation(3, token + 1);
            EmitFrameInitialization(token, token + 1);
            if (token != 0)
            {
                SaveOutgoingX(0, 0);
            }
            owner.MoveToX0(XRegisterTag, 2);
            owner.EmitCallLine(producer, location);
            owner.EmitFieldCall(2, entries[(producer.Function, 2)]);
            owner.Op(IsTuple, LabelTag, badmatch);
            owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
            owner.EmitTupleElement(0, 1);
            owner.Op(TryEnter, YRegisterTag, token);
            owner.Operand(LabelTag, continuation.Handler);
            if (token == 0)
            {
                owner.EmitConstant(selectors.Single(), 0);
            }
            else
            {
                ReloadOutgoingY(0, 0);
                owner.EmitSlotKills([0]);
            }
            owner.EmitCallLine(dispatch, CallLocation(producer, location));
            owner.EmitFieldCall(2, entries[(dispatch.Function, 2)]);
            EmitTaggedTryContinuation(
                success,
                tags,
                token + 1,
                continuation
            );

            Mark(badmatch);
            var previous = CallLocation(dispatch, CallLocation(producer, location));
            owner.EmitArithmeticLine(match.SourceLine, ref previous);
            owner.Op(BadMatch, AtomTag, owner.Intern(matchFailure.Name));

            return true;
        }

        private bool TryEmitGuardedTaggedTryDispatch(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [var guarded, { Guard: null } plain]
                || ReadTaggedTryCall(guarded) is not { } projected || ReadTaggedTryCall(plain) is not { } direct
                || guarded.Guard is not Expr.Call
                {
                    DynamicRemote: false, Function: AutoImportNames.IsBinary, Arguments: [Expr.Variable tested]
                } guard || tested.Name != projected.Input.Name || !owner.ResolvesErlangBif(guard)
                || projected.Call.Arguments[1] is not Expr.Call
                {
                    DynamicRemote: false, Function: AutoImportNames.Element,
                    Arguments: [Expr.Literal { Value: Integer position }, Expr.Call
                    {
                        Arguments: [Expr.Variable producerInput]
                    } producer]
                } projection
                || position.Value <= 0 || position.Value > int.MaxValue
                || !owner.ResolvesErlangBif(projection) || !HasOrdinaryClosedTryTarget(producer)
                || producerInput.Name != projected.Input.Name
                || direct.Call.Arguments[1] is not Expr.Variable directInput || directInput.Name != direct.Input.Name
                || projected.Call.Function != direct.Call.Function)
            {
                return false;
            }

            var projectedContinuation = ReserveTaggedTryContinuation();
            int nonBinary = Label();
            owner.Op(IsBinary, LabelTag, nonBinary);
            owner.Operand(XRegisterTag, 1);
            EmitFrameAllocation(2, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            owner.Op(TryEnter, YRegisterTag, 1);
            owner.Operand(LabelTag, projectedContinuation.Handler);
            owner.MoveToX0(XRegisterTag, 1);
            owner.EmitCallLine(producer, location);
            owner.EmitFieldCall(1, entries[(producer.Function, 1)]);
            var producerLocation = CallLocation(producer, location);
            owner.EmitCallLine(projection, producerLocation);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Element, 2));
            owner.LiteralOperand(position);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.MoveToX0(YRegisterTag, 0);
            EmitFrameInitialization(0, 1);
            owner.EmitCallLine(projected.Call, CallLocation(projection, producerLocation));
            owner.EmitFieldCall(2, entries[(projected.Call.Function, 2)]);
            EmitTaggedTryContinuation(
                projected.Success,
                projected.Tags,
                2,
                projectedContinuation
            );

            var directContinuation = ReserveTaggedTryContinuation();
            Mark(nonBinary);
            EmitFrameAllocation(2, 1);
            owner.Op(TryEnter, YRegisterTag, 0);
            owner.Operand(LabelTag, directContinuation.Handler);
            owner.EmitCallLine(direct.Call, location);
            owner.EmitFieldCall(2, entries[(direct.Call.Function, 2)]);
            EmitTaggedTryContinuation(
                direct.Success,
                direct.Tags,
                1,
                directContinuation
            );

            return true;
        }

        private (Pattern.Variable Input, Expr.Call Call, Atom Success, (Atom Wrapped, Atom Inner) Tags)? ReadTaggedTryCall(Clause clause)
        {
            if (clause is not
                {
                    Patterns: [Pattern.Variable selector, Pattern.Variable input],
                    Body: Expr.Try
                    {
                        Clauses.Count: 0, After: null, Catches: [var caught],
                        Body: Expr.Tuple
                        {
                            Items:
                                [
                                    Expr.Literal { Value: Atom success },
                                    Expr.Call { Arguments: [Expr.Variable selected, _] } call
                                ]
                        }
                    }
                }
                || !DistinctBindings(selector, input) || selected.Name != selector.Name || !HasOrdinaryClosedTryTarget(call)
                || !ReadClosedTryCatch(caught, [selector, input], out var tags))
            {
                return null;
            }

            return (input, call, success, tags);
        }

        private (int Handler, int Accept, int Unwrapped, int Rethrow) ReserveTaggedTryContinuation() =>
            (Label(), Label(), Label(), Label());

        private void EmitTaggedTryContinuation(
            Atom success,
            (Atom Wrapped, Atom Inner) tags,
            int frame,
            (int Handler, int Accept, int Unwrapped, int Rethrow) continuation
        )
        {
            int token = frame - 1;
            owner.Op(TryEnd, YRegisterTag, token);
            owner.Op(TestHeap, BeamWire.UnsignedTag, 3);
            owner.Operand(BeamWire.UnsignedTag, 1);
            EmitTagTuple(success, XRegisterTag, 0);
            owner.EmitFrameReturn(frame);

            Mark(continuation.Handler);
            owner.Op(TryCase, YRegisterTag, token);
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                token
            );
            owner.instructions.WriteByte(SelectValue);
            owner.EmitTypedRegister(0, AtomTypeBits);
            owner.Operand(LabelTag, continuation.Rethrow);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 4);
            owner.LiteralOperand(Term.A(ErlangExceptionClasses.Error));
            owner.Operand(LabelTag, continuation.Accept);
            owner.LiteralOperand(Term.A(ErlangExceptionClasses.Exit));
            owner.Operand(LabelTag, continuation.Accept);

            Mark(continuation.Accept);
            EmitCatchTag(1, tags.Wrapped, continuation.Unwrapped);
            owner.EmitTuplePart(1, 1, 0);
            EmitCatchTag(0, tags.Inner, continuation.Unwrapped);
            owner.Op(GetTupleElement, XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(YRegisterTag, token);
            EmitCaughtResult();

            Mark(continuation.Unwrapped);
            EmitCaughtResult();

            Mark(continuation.Rethrow);
            owner.Op(Raise, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);

            void EmitCatchTag(int register, Atom tag, int failure)
            {
                owner.Op(IsTaggedTuple, LabelTag, failure);
                owner.Operand(XRegisterTag, register);
                owner.Operand(BeamWire.UnsignedTag, 2);
                owner.LiteralOperand(tag);
            }

            void EmitCaughtResult()
            {
                owner.MoveToX0(XRegisterTag, 2);
                owner.instructions.WriteByte(BuildStacktrace);
                owner.Op(TestHeap, BeamWire.UnsignedTag, 9);
                owner.Operand(BeamWire.UnsignedTag, 1);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(YRegisterTag, token);
                owner.Operand(XRegisterTag, 0);
                EmitTagTuple(tags.Inner, XRegisterTag, 0);
                EmitTagTuple(tags.Wrapped, XRegisterTag, 0);
                owner.EmitFrameReturn(frame);
            }

            void EmitTagTuple(Atom tag, int fieldKind, int field)
            {
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(tag);
                owner.Operand(fieldKind, field);
            }
        }

        private static bool ReadClosedTryCatch(
            Clause caught,
            Pattern.Variable[] parameters,
            out (Atom Wrapped, Atom Inner) tags
        )
        {
            tags = default;
            if (caught is not
                {
                    Patterns: [Pattern.Tuple { Items: [Pattern.Variable kind, Pattern.Variable reason, Pattern.Variable stack] }],
                    Body: Expr.Case
                    {
                        Value: Expr.Variable inspected,
                        Clauses:
                        [
                        {
                            Guard: null,
                            Patterns:
                                [
                                    Pattern.Tuple
                                {
                                    Items:
                                        [
                                            Pattern.Literal { Value: Atom wrapped },
                                            Pattern.Tuple { Items: [Pattern.Literal { Value: Atom inner }, Pattern.Variable unwrapped] }
                                        ]
                                }
                                ],
                            Body: var recognized
                        },
                        { Guard: null, Patterns: [Pattern.Variable original], Body: var fallback }
                        ]
                    }
                }
                || !DistinctBindings([.. parameters, kind, reason, stack, unwrapped])
                || !DistinctBindings([.. parameters, kind, reason, stack, original])
                || inspected.Name != reason.Name
                || !ReadCatchClasses(caught.Guard, kind.Name)
                || !ReturnsTaggedStack(recognized, unwrapped.Name) || !ReturnsTaggedStack(fallback, original.Name))
            {
                return false;
            }

            tags = (wrapped, inner);

            return true;

            bool ReturnsTaggedStack(Expr expression, string expected) => expression is Expr.Tuple
            {
                Items:
                [
                    Expr.Literal { Value: Atom outerTag },
                    Expr.Tuple
                {
                    Items:
                        [
                            Expr.Literal { Value: Atom innerTag },
                            Expr.Tuple { Items: [Expr.Variable captured, Expr.Variable trace] }
                        ]
                }
                ]
            } && outerTag.Equals(wrapped) && innerTag.Equals(inner) && captured.Name == expected && trace.Name == stack.Name;
        }

        private static bool ReadCatchClasses(Expr? guard, string parameter)
        {
            IReadOnlyList<Expr>? alternatives = guard switch
            {
                Expr.GuardAlternatives { Items.Count: 2 } choices => choices.Items,
                Expr.Binary { Operator: ErlangOperators.OrElse } disjunction => [disjunction.Left, disjunction.Right],
                _ => null
            };

            return alternatives is [var first, var second]
                && (ReadsClass(first, ErlangExceptionClasses.Error) && ReadsClass(second, ErlangExceptionClasses.Exit)
                    || ReadsClass(second, ErlangExceptionClasses.Error) && ReadsClass(first, ErlangExceptionClasses.Exit));

            bool ReadsClass(Expr expression, string name) => expression is Expr.Binary
            {
                Operator: ErlangOperators.ExactEqual,
                Left: Expr.Variable variable,
                Right: Expr.Literal { Value: Atom atom }
            } && variable.Name == parameter && atom.Name == name;
        }

        private Atom? ReadClosedTupleOrAtomFailure(Expr.Call root)
        {
            var seen = new HashSet<(string, int)>();
            Atom? failure = null;
            bool allowsTuple = false;
            bool proven = ReadCall(root);

            return proven && allowsTuple ? failure : null;

            bool ReadCall(Expr.Call call)
            {
                if (!HasOrdinaryClosedTryTarget(call))
                {
                    return false;
                }

                var signature = (call.Function, call.Arguments.Count);

                // A recursive tail path has no independent result. Check every
                // exit from each visited function before accepting the summary.
                return !seen.Add(signature) || localFunctions[signature].Clauses.All(clause => Read(clause.Body));
            }

            bool Read(Expr expression)
            {
                switch (expression)
                {
                    case Expr.Tuple { Items.Count: 2 }:
                        allowsTuple = true;

                        return true;
                    case Expr.Literal { Value: Atom atom }:
                        if (failure is not null && !failure.Equals(atom))
                        {
                            return false;
                        }

                        failure = atom;

                        return true;
                    case Expr.Sequence { Items: [.., var last] }:
                        return Read(last);
                    case Expr.Case decision:
                        return decision.Clauses.All(clause => Read(clause.Body));
                    case Expr.Call call:
                        return ReadCall(call);
                    default:
                        return false;
                }
            }
        }

        private Atom? ReadClosedForwardedAtom(FunctionDefinition function, int register)
        {
            var active = new HashSet<(string, int, int)>();

            return Read(function, register);

            Atom? Read(FunctionDefinition target, int argument)
            {
                if (!CanEmitClosedTryTuple(target) || !active.Add((target.Name, target.Arity, argument)))
                {
                    return null;
                }

                Atom? result = null;
                bool proven = HasOnlyLocalCalls(
                    target,
                    target.Arity,
                    (caller, call) =>
                    {
                        Atom? value = call.Arguments[argument] switch
                        {
                            Expr.Literal { Value: Atom constant } => constant,
                            Expr.Variable variable when ReadForwardedArgument(caller, call, variable.Name) is int index => Read(caller, index),
                            _ => null
                        };
                        if (value is null || result is not null && !result.Equals(value))
                        {
                            return false;
                        }

                        result = value;

                        return true;
                    }
                );
                active.Remove((target.Name, target.Arity, argument));

                return proven ? result : null;
            }
        }

        private static int? ReadForwardedArgument(FunctionDefinition caller, Expr.Call call, string name)
        {
            if (caller.Clauses is not [{ Guard: null } clause]
                || clause.Patterns.Any(pattern => pattern is not Pattern.Variable { })
                || clause.Patterns.OfType<Pattern.Variable>().Count(pattern => pattern.Name == name) != 1
                || name == VariableScopeNames.Wildcard)
            {
                return null;
            }

            Expr expression = clause.Body is Expr.Sequence { Items: [.., var last] } ? last : clause.Body;
            if (expression is Expr.Try @try)
            {
                expression = @try.Body;
            }

            if (!ReferenceEquals(expression, call)
                && !(expression is Expr.Tuple tuple && tuple.Items.Any(item => ReferenceEquals(item, call))))
            {
                return null;
            }

            for (int index = 0; index < clause.Patterns.Count; index++)
            {
                if (clause.Patterns[index] is Pattern.Variable variable && variable.Name == name)
                {
                    return index;
                }
            }

            return null;
        }

        private bool CanEmitClosedTryTuple(FunctionDefinition function) => owner.SsaTypeInferenceEnabled
            && !owner.ModuleOptimizationDisabled && owner.OnLoadFunction is null && recursiveClosure is null
            && !owner.IsDeclaredNative((function.Name, function.Arity));

        private bool HasOrdinaryClosedTryTarget(Expr.Call call)
        {
            var signature = (call.Function, call.Arguments.Count);

            return call is { Module: null, DynamicRemote: false } && entries.ContainsKey(signature)
                && localFunctions.ContainsKey(signature) && !owner.IsDeclaredNative(signature);
        }
    }
}
