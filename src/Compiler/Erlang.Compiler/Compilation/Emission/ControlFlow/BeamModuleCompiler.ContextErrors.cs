using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ContextError(Term Tag, Term Category);

        private static ContextError? ReadContextError(Expr expression, Erlang.Pattern.Variable context, Erlang.Pattern.Variable? reason)
        {
            if (expression is not Expr.Tuple
                {
                    Items: [Expr.Literal tag, Expr.Tuple
                    {
                        Items: [
                Expr.Literal category, Expr.Variable original, ..]
                    } payload]
                } || original.Name != context.Name)
            {
                return null;
            }

            return (reason is null ? payload.Items.Count == 2 : payload.Items is [_, _, Expr.Variable value] && value.Name == reason.Name)
                ? new(tag.Value, category.Value) : null;
        }

        private void EmitContextError(
            ContextError error,
            int context,
            int? saved,
            int slots,
            bool noReason = false
        )
        {
            EmitOwnedRecordHeap(noReason ? 6 : 7, noReason || saved.HasValue ? 0 : 1);
            if (!noReason && !saved.HasValue)
            {
                owner.EmitTuplePart(0, 1, 0);
            }

            owner.EmitTupleHeader(XRegisterTag, noReason ? 2 : 3);
            owner.LiteralOperand(error.Category);
            owner.Operand(YRegisterTag, context);
            if (!noReason)
            {
                owner.Operand(saved.HasValue ? YRegisterTag : XRegisterTag, saved ?? 0);
            }

            EmitCallbackPair(error.Tag);
            owner.EmitFrameReturn(slots);
        }

        private void EmitTagPair(
            int register,
            Atom yes,
            int success,
            Atom no,
            int failure,
            int other
        )
        {
            EmitAtomMatrixSelection(register, other, new[] { (yes, success), (no, failure) }
                .OrderBy(row => row.Item1, Comparer<Atom>.Create(CompareAtoms)));
        }

        // Only the rejected payload survives the conversion call. The cache,
        // the lookup reply and the next result have disjoint lifetimes in X0.
        private bool TryEmitProjectedContext(Expr expression)
        {
            if (expression is not Expr.Case
                {
                    Value: Expr.Call lookup, Clauses: [
                    {
                        Guard: null, Patterns: [Pattern.Literal { Value: Atom missing }],
                        Body: Expr.Sequence
                        {
                            Items: [
                                var discarded,
                                Expr.Match { Pattern: Pattern.Variable result, Value: Expr.Case choose },
                                Expr.Case { Value: Expr.Variable checkedResult } check]
                        }
                    },
                    { Guard: null, Patterns: [Pattern.Variable hit], Body: Expr.Variable kept }]
                }
                || !DistinctBindings(hit) || kept.Name != hit.Name
                || DiscardedCall(discarded) is not { } effect
                || choose is not
                {
                    Value: Expr.Call query, Clauses: [
                    {
                        Guard: null, Patterns: [Pattern.Tuple
                        {
                            Items: [
                        Pattern.Literal { Value: Atom present }, Pattern.Variable item]
                        }],
                        Body: Expr.Call { Arguments: [Expr.List { Items: [Expr.Variable read], Tail: null }] } use
                    },
                    {
                        Guard: null, Patterns: [Pattern.Literal { Value: Atom absent }],
                        Body: Expr.Call { Arguments.Count: 0 } otherwise
                    }]
                }
                || item.Name != read.Name || result.Name != checkedResult.Name
                || check.Clauses is not [
                { Guard: null, Patterns: [Pattern.Literal { Value: Atom success }], Body: Expr.Call finish },
                {
                    Guard: null, Patterns: [Pattern.Tuple
                    {
                        Items: [
                        Pattern.Literal { Value: Atom failed }, Pattern.Variable reason]
                    }],
                    Body: Expr.Call
                    {
                        Arguments: [
                            Expr.Tuple { Items: [Expr.Literal { Value: Atom category }, Expr.Call convert] },
                            var middle,
                            Expr.List
                        {
                            Tail: null, Items: [Expr.Tuple
                            {
                                Items: [
                                Expr.Literal { Value: Atom context },
                                Expr.Map
                                {
                                    Base: null, Fields: [
                                    { Exact: false, Key: Expr.Literal { Value: Atom reasonKey }, Value: Expr.Variable original },
                                    { Exact: false, Key: Expr.Literal { Value: Atom fixedKey }, Value: var fixedValue }]
                                }]
                            }]
                        }]
                    } raise
                }]
                || !DistinctBindings(item, result, reason) || original.Name != reason.Name
                || !MatchesVariables(convert.Arguments, reason)
                || AtomDispatchOrder.Compare(reasonKey, fixedKey) >= 0
                || !TryFoldSourceConstant(middle, out var argument)
                || !TryFoldSourceConstant(fixedValue, out var constant)
                || !TryResolveOrdinaryCallTarget(lookup, out _) || !TryReadStartConstants(lookup, out var initial)
                || !TryResolveOrdinaryCallTarget(effect, out _) || !TryReadStartConstants(effect, out var setup)
                || !TryResolveOrdinaryCallTarget(query, out _) || !TryReadStartConstants(query, out var options)
                || !TryResolveOrdinaryCallTarget(finish, out _) || !TryReadStartConstants(finish, out var final)
                || !TryResolveOrdinaryCallTarget(use, out _) || !TryResolveOrdinaryCallTarget(otherwise, out _)
                || !TryResolveOrdinaryCallTarget(convert, out _)
                || !TryResolveOrdinaryCallTarget(raise, out _, allowControlTransfer: true))
            {
                return false;
            }

            int cached = Label();
            int noItem = Label();
            int join = Label();
            int completed = Label();
            int badResult = Label();
            int badQuery = Label();
            EmitFrameAllocation(0, 1);
            owner.InitStackSlot(0);
            owner.EmitIndependentCallMoves(initial);
            var at = EmitBranchCall(lookup, location);
            EmitColumnComparison(0, missing, cached);
            owner.EmitIndependentCallMoves(setup);
            at = EmitBranchCall(effect, at);
            owner.EmitIndependentCallMoves(options);
            at = EmitBranchCall(query, at);
            EmitProjectionTest(IsTuple, 0, noItem);
            EmitProvenTupleTag(
                0,
                present,
                2,
                badQuery
            );
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            owner.EmitTuplePart(0, 1, 0);
            EmitWindowSingleton(XRegisterTag, 0, 0);
            EmitBranchCall(use, at);
            JumpTo(join);
            Mark(noItem);
            EmitColumnComparison(0, absent, badQuery);
            EmitBranchCall(otherwise, at);
            Mark(join);
            EmitProjectionTest(IsTuple, 0, completed);
            EmitProvenTupleTag(
                0,
                failed,
                2,
                badResult
            );
            owner.EmitTuplePart(
                0,
                1,
                0,
                outputTag: YRegisterTag
            );
            ReloadOutgoingY(0, 0);
            var converted = EmitBranchCall(convert, default);
            EmitMapInstruction(
                false,
                0,
                null,
                1,
                2,
                destination: 1
            );
            owner.LiteralOperand(reasonKey);
            owner.Operand(YRegisterTag, 0);
            owner.LiteralOperand(fixedKey);
            owner.LiteralOperand(constant);
            EmitOwnedRecordHeap(6 + ConsHeapWords, 2);
            EmitTaggedValue(category, 0, 0);
            EmitTaggedValue(context, 1, 1);
            EmitWindowSingleton(XRegisterTag, 1, 2);
            owner.EmitConstant(argument, 1);
            EmitBranchTail(raise, 1, converted);
            Mark(completed);
            EmitColumnComparison(0, success, badResult);
            owner.EmitIndependentCallMoves(final);
            EmitBranchTail(finish, 1, default);
            Mark(cached);
            owner.EmitFrameReturn(1);
            EmitBooleanCaseFailure(badResult, CaseSourceLocation(check));
            EmitBooleanCaseFailure(badQuery, CaseSourceLocation(choose));

            return true;
        }

        // A retry selected by nested tags keeps the original reply across
        // the fallback calls. Reuse the first slot as soon as the base value
        // has gone into the last cons. Only the retry edge can trim the frame.
        private bool TryEmitAliasedRetry(Expr expression)
        {
            if (expression is not Expr.Sequence
                {
                    Items: [
                Expr.Match { Pattern: Pattern.Variable root, Value: Expr.Call start },
                Expr.Match { Pattern: Pattern.Variable name, Value: var constant },
                Expr.Match
                    {
                        Pattern: Pattern.Variable ready, Value: Expr.Call
                        {
                            Arguments: [
                    Expr.List { Tail: null, Items: [Expr.Variable original, var part, Expr.Variable last] }]
                        } prepare
                    },
                Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable input, var flag] } attempt, Clauses: [
                        { Guard: null, Patterns: [Pattern.Literal { Value: Atom accepted }], Body: Expr.Literal returned },
                        {
                            Guard: null, Patterns: [AliasPattern alias], Body: Expr.Sequence
                            {
                                Items: [
                        Expr.Match
                                {
                                    Pattern: Pattern.Variable variant, Value: Expr.Case
                                    {
                                        Value: Expr.Call select, Clauses: [
                                        { Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, var unused] }], Body: var fixedChoice },
                                        { Guard: null, Patterns: [var any], Body: Expr.Call fallback }]
                                    }
                                },
                        Expr.Match
                                {
                                    Pattern: Pattern.Variable next, Value: Expr.Call
                                    {
                                        Arguments: [
                            Expr.List { Tail: null, Items: [Expr.Variable again, var prefix, Expr.Variable chosen] }]
                                    } combine
                                },
                        Expr.Match
                                {
                                    Pattern: Pattern.Variable found, Value: Expr.Call
                                    {
                                        Arguments: [
                            Expr.Call
                                        {
                                            Arguments: [Expr.List
                                            {
                                                Tail: null, Items: [Expr.Variable seed,
                                Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.Variable basename, Right: var suffix }]
                                            }]
                                        } expand, var mode]
                                    } inspect
                                },
                        Expr.Case
                                {
                                    Value: Expr.Variable candidates, Clauses: [
                                    { Guard: null, Patterns: [var empty], Body: Expr.Variable initial },
                                    {
                                        Guard: null, Patterns: [var other], Body: Expr.Sequence
                                        {
                                            Items: [
                                Expr.Match
                                            {
                                                Pattern: Pattern.Variable retry, Value: Expr.Call
                                                {
                                                    Arguments: [
                                    Expr.List { Tail: null, Items: [Expr.Variable parent, Expr.Variable leaf] }]
                                                } build
                                            },
                                Expr.Call { Arguments: [Expr.Variable path, var retryFlag] } repeat]
                                        }
                                    }]
                                }]
                            }
                        },
                        { Guard: null, Patterns: [Pattern.Variable skipped], Body: Expr.Variable passthrough }]
                    }]
                }
                || !accepted.Equals(returned.Value) || !TryReadPatternAlias(alias, out var saved, out var shape)
                || shape is not Pattern.Tuple
                {
                    Items: [Pattern.Literal { Value: Atom outer },
                    Pattern.Tuple { Items: [Pattern.Literal { Value: Atom inner }, var ignored] }]
                }
                || !IsWildcard(ignored) || !IsWildcard(any) || !IsWildcard(unused) || !IsWildcard(other) || !IsEmptyListPattern(empty)
                || !DistinctBindings(
                    root,
                    name,
                    ready,
                    skipped
                ) || skipped.Name != passthrough.Name
                || !DistinctBindings(
                    root,
                    name,
                    ready,
                    saved,
                    variant,
                    next,
                    found,
                    retry
                )
                || root.Name != original.Name || last.Name != name.Name || input.Name != ready.Name
                || again.Name != root.Name || chosen.Name != variant.Name || seed.Name != next.Name
                || basename.Name != name.Name || candidates.Name != found.Name || initial.Name != saved.Name
                || parent.Name != next.Name || leaf.Name != name.Name || path.Name != retry.Name
                || !TryReadStartConstants(start, out var opening) || !TryReadStartConstants(select, out var options)
                || !TryReadStartConstants(fallback, out var defaults)
                || !TryFoldSourceConstant(fixedChoice, out var choice)
                || !TryFoldSourceConstant(part, out var component) || !TryFoldSourceConstant(prefix, out var middle)
                || !TryFoldSourceConstant(constant, out var end) || !TryFoldSourceConstant(suffix, out var extension)
                || !TryFoldSourceConstant(mode, out var selector) || !TryFoldSourceConstant(flag, out var firstArg)
                || !TryFoldSourceConstant(retryFlag, out var finalArg)
                || !new[] { start, prepare, attempt, select, fallback, combine, expand, inspect, build, repeat }
                    .All(call => TryResolveOrdinaryCallTarget(call, out _)))
            {
                return false;
            }

            var elements = new Stack<Term>();
            var tail = end;
            while (tail is Cons cons)
            {
                elements.Push(cons.Head);
                tail = cons.Tail;
            }

            if (tail is not Nil)
            {
                return false;
            }

            foreach (Term head in elements)
            {
                extension = new Cons(head, extension);
            }

            int done = Label();
            int restore = Label();
            int choose = Label();
            int merge = Label();
            EmitFrameAllocation(0, 2);
            owner.EmitSlotKills([0, 1]);
            owner.EmitIndependentCallMoves(opening);
            var at = EmitBranchCall(start, location);
            SaveAndCons(Term.List(component, end));
            at = EmitBranchCall(prepare, at);
            owner.EmitConstant(firstArg, 1);
            at = EmitBranchCall(attempt, at);
            SaveOutgoingX(0, 0);
            EmitProjectionTest(IsTuple, 0, done);
            EmitProvenTupleTag(
                0,
                outer,
                2,
                restore
            );
            owner.EmitTuplePart(0, 1, 0);
            EmitDetailRecordTest(
                0,
                2,
                inner,
                restore
            );
            owner.EmitIndependentCallMoves(options);
            at = EmitBranchCall(select, at);
            EmitDetailRecordTest(
                0,
                2,
                tag,
                choose
            );
            owner.EmitConstant(choice, 0);
            JumpTo(merge);
            Mark(choose);
            owner.EmitIndependentCallMoves(defaults);
            EmitBranchCall(fallback, at);
            Mark(merge);
            EmitOwnedRecordHeap(3 * ConsHeapWords, 1);
            EmitWindowSingleton(XRegisterTag, 0, 0);
            EmitBranchCons(() => owner.LiteralOperand(middle), 0, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 1), 0, 0);
            owner.EmitSlotKills([1]);
            at = EmitBranchCall(combine, default);
            SaveAndCons(Term.List(extension));
            at = EmitBranchCall(expand, at);
            owner.EmitConstant(selector, 1);
            at = EmitBranchCall(inspect, at);
            EmitColumnComparison(
                0,
                Nil.Value,
                restore,
                ExactNotEqualTest
            );
            EmitOwnedRecordHeap(ConsHeapWords, 0);
            owner.Op(PutList, YRegisterTag, 1);
            owner.LiteralOperand(Term.List(end));
            owner.Operand(XRegisterTag, 0);
            EmitRangeTrim(2, 0);
            at = EmitBranchCall(build, at);
            owner.EmitConstant(finalArg, 1);
            EmitBranchTail(repeat, 0, at);
            Mark(restore);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(2);
            Mark(done);
            owner.EmitFrameReturn(2);

            return true;

            void SaveAndCons(Term suffix)
            {
                EmitOwnedRecordHeap(ConsHeapWords, 1);
                owner.Op(PutList, XRegisterTag, 0);
                owner.LiteralOperand(suffix);
                owner.Operand(XRegisterTag, 1);
                SaveOutgoingX(0, 1);
                owner.MoveToX0(XRegisterTag, 1);
            }
        }

        // Track only normal exits. A tagged result constrains its payload
        // only on the matching edge. A recursive edge contributes no extra
        // exits and at least one concrete matching result must be present.
        private bool ReturnsBinaryPair(Expr.Call producer, Atom tag)
        {
            var seen = new HashSet<(string, int)>();
            bool found = false;

            return Check(producer, null, null) && found;

            bool Check(Expr e, FunctionDefinition? target, Clause? root)
            {
                switch (e)
                {
                    case Expr.Sequence { Items: [.., var last] }:
                        return Check(last, target, root);
                    case Expr.Block block:
                        return Check(block.Body, target, root);
                    case Expr.Call { Module: null, DynamicRemote: false } call:
                        var key = (call.Function, call.Arguments.Count);
                        if (owner.IsDeclaredNative(key) || !localFunctions.TryGetValue(key, out var callee))
                        {
                            return false;
                        }

                        return !seen.Add(key) || callee.Clauses.All(row => Check(row.Body, callee, row));
                    case Expr.Try region:
                        return region.Clauses.All(Identity) && Check(region.Body, target, root)
                            && region.Catches.All(row => Check(row.Body, target, root));
                    case Expr.Receive receive:
                        return receive.Clauses.All(row => Check(row.Body, target, root))
                            && (receive.After is null || Check(receive.After, target, root));
                    case Expr.Case choice:
                        return choice.Clauses.All(row => Check(row.Body, target, root));
                    case Expr.Tuple { Items: [Expr.Literal { Value: Atom kind }, var field] }:
                        if (!kind.Equals(tag))
                        {
                            return true;
                        }

                        found = true;
                        if (field is Expr.Literal { Value: BitString { IsBinary: true } }
                            || field is Expr.Bits bits && bits.Segments.All(segment =>
                                segment.Unit % BitSyntaxDefaults.BinaryUnit == 0
                                || FixedSize(segment) is int size && size * segment.Unit % BitSyntaxDefaults.BinaryUnit == 0))
                        {
                            return true;
                        }

                        if (target is null || root is null || field is not Expr.Variable arg)
                        {
                            return false;
                        }

                        int index = Array.FindIndex(root.Patterns.ToArray(),
                            p => p is Pattern.Variable v && !IsWildcard(v) && v.Name == arg.Name);

                        return index >= 0 && HasBinaryLocalArgument(target, null, inputIndex: index);
                    case Expr.Literal { Value: TupleTerm { Items: [Atom literalKind, var literalField] } }:
                        if (!literalKind.Equals(tag))
                        {
                            return true;
                        }

                        found = true;

                        return literalField is BitString { IsBinary: true };
                    default:
                        return false;
                }
            }

            static bool Identity(Clause row) =>
                row is { Patterns: [var p], Body: Expr.Variable value }
                && (p is Pattern.Variable v && !IsWildcard(v) && v.Name == value.Name
                    || p is AliasPattern a && TryReadPatternAlias(a, out var whole, out _)
                        && !IsWildcard(whole) && value.Name == whole.Name);
        }

        private bool TryEmitJoinedRecovery(Expr expression)
        {
            if (expression is not Expr.Sequence
                {
                    Items: [
                Expr.Match { Pattern: Pattern.Variable first, Value: var initial },
                Expr.Case
                    {
                        Value: Expr.Call read1, Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable left] }],
                            Body: Expr.Sequence
                            {
                                Items: [
                        Expr.Match { Pattern: Pattern.Variable second, Value: var extra },
                        Expr.Case
                                {
                                    Value: Expr.Call read2, Clauses: [
                                    {
                                        Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal same, Pattern.Variable right] }],
                                        Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [var bits] } finish
                                    },
                                    {
                                        Guard: null, Patterns: [Pattern.Variable error], Body: Expr.Sequence
                                        {
                                            Items: [
                                Expr.Case { Value: Expr.Call { Arguments: [var severity, var source] } allow } condition,
                                Expr.Call { Module: null, DynamicRemote: false } recover]
                                        }
                                    }]
                                }]
                            }
                        },
                        { Guard: null, Patterns: [Pattern.Variable miss], Body: Expr.Variable passThrough }]
                    }]
                }
                || !tag.Equals(same.Value) || !DistinctBindings(first, miss) || miss.Name != passThrough.Name
                || !DistinctBindings(
                    first,
                    left,
                    second,
                    right
                ) || !DistinctBindings(
                    first,
                    left,
                    second,
                    error
                )
                || !MatchesVariables(read1.Arguments, first) || !MatchesVariables(read2.Arguments, second)
                || !TryFoldSourceConstant(initial, out var a) || !TryFoldSourceConstant(extra, out var b)
                || finish.Function != recover.Function || !entries.TryGetValue((finish.Function, 1), out int entry)
                || !MatchesVariables(recover.Arguments, left)
                || !ReadBooleanBranches(condition, out var yes, out var no) || !TryFoldSourceConstant(no, out _)
                || yes is not Expr.Call apply || ResolveProperApply(apply) is not
                {
                    Arguments: [
                    var meta, var priorityExpr, var fmt, Expr.List { Items: [Expr.Variable err], Tail: null }]
                } log
                || err.Name != error.Name || !TryResolveOrdinaryCallTarget(log, out _) || !TryResolveOrdinaryCallTarget(allow, out _)
                || !TryFoldSourceConstant(severity, out var level) || !TryFoldSourceConstant(source, out var context)
                || !TryFoldSourceConstant(meta, out var metadata) || !TryFoldSourceConstant(priorityExpr, out var priority)
                || !TryFoldSourceConstant(fmt, out var format)
                || ReadAlignedAppend(bits, left, right) is not { Segments.Count: 2 } join
                || !ReturnsBinaryPair(read1, tag) || !ReturnsBinaryPair(read2, tag))
            {
                return false;
            }

            int pass = Label();
            int fallback = Label();
            int enabled = Label();
            int resume = Label();
            int bad = Label();
            EmitFrameAllocation(0, 2);
            owner.EmitSlotKills([0, 1]);
            owner.EmitConstant(a, 0);
            var at = EmitBranchCall(read1, location);
            SaveOutgoingX(0, 1);
            EmitProvenTupleTag(
                0,
                tag,
                2,
                pass
            );
            owner.EmitConstant(b, 0);
            at = EmitBranchCall(read2, at);
            owner.EmitTuplePart(
                1,
                1,
                1,
                YRegisterTag,
                YRegisterTag
            );
            SaveOutgoingX(0, 0);
            EmitProvenTupleTag(
                0,
                tag,
                2,
                fallback
            );
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitArithmeticLine(join.Expression.SourceLine, ref at);
            owner.BeginBinaryConstruction(
                0,
                1,
                BitSyntaxDefaults.BinaryUnit,
                0,
                join.Segments.Count,
                0
            );
            for (int index = 0; index < join.Segments.Count; index++)
            {
                var segment = join.Segments[index];
                EmitBinaryConstructionSegment(segment);
                owner.EmitTypedRegister(
                    1 - index,
                    MatchableTypeBits,
                    registerTag: index == 0 ? YRegisterTag : XRegisterTag,
                    unit: BitSyntaxDefaults.BinaryUnit
                );
                owner.LiteralOperand(((Expr.Literal)segment.Size).Value);
            }

            EmitTailLocal(entry, 1, 2);
            Mark(fallback);
            owner.EmitConstant(context, 1);
            owner.EmitConstant(level, 0);
            at = EmitBranchCall(allow, default);
            EmitBooleanSelector(enabled, resume, bad);
            EmitOwnedRecordHeap(ConsHeapWords, 0);
            EmitWindowSingleton(YRegisterTag, 0, 3);
            owner.EmitConstant(priority, 1);
            owner.EmitConstant(format, 2);
            owner.EmitSlotKills([0]);
            owner.EmitConstant(metadata, 0);
            EmitBranchCall(log, at);
            Mark(resume);
            ReloadOutgoingY(1, 0);
            EmitTailLocal(entry, 1, 2);
            Mark(pass);
            owner.EmitFrameReturn(2);
            EmitBooleanCaseFailure(bad, null);

            return true;
        }

        private bool TryEmitContextErrors(FunctionDefinition function)
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure)
            {
                return false;
            }

            return function.Arity switch
            {
                0 => !owner.ModuleOptimizationDisabled && owner.SsaTypeInferenceEnabled
                    && !owner.IsDeclaredNative((function.Name, function.Arity))
                    && function.Clauses is [{ Guard: null, Patterns: [], Body: var body }]
                    && (TryEmitProjectedContext(body) || TryEmitAliasedRetry(body) || TryEmitJoinedRecovery(body)),
                1 => TryEmitRetainedStream(function),
                2 => TryEmitRequestEncoding(function) || TryEmitConvertedContext(function),
                _ => false
            };
        }

        private bool TryEmitConvertedContext(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable source, Erlang.Pattern.Variable target],
                    Guard: null, Body: Expr.Case
                    {
                        Value: Expr.Call { Module: null, DynamicRemote: false } read, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom ok }, Erlang.Pattern.Variable term] }],
                            Body: Expr.Case
                            {
                                Value: Expr.Call { Arguments: [Expr.Variable destination, Expr.Call convert] } write,
                                Clauses: [
                                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom done }], Body: Expr.Literal kept },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [Erlang.Pattern.Literal { Value: Atom failed },
                                    Erlang.Pattern.Variable reason]
                                    }], Body: var error
                                }]
                            } choice
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable any], Body: Expr.Variable other }]
                    }
                }]
                || !DistinctBindings(
                    source,
                    target,
                    term,
                    reason
                ) || !DistinctBindings(source, target, any)
                || target.Name != destination.Name || any.Name != other.Name || !done.Equals(kept.Value)
                || !MatchesVariables(read.Arguments, source) || !IsUnaryBif(convert, AutoImportNames.TermToBinary, term)
                || !TryResolveOrdinaryCallTarget(write, out _) || ReadContextError(error, target, reason) is not { } failure
                || !localFunctions.TryGetValue((read.Function, 1), out var producer) || owner.IsDeclaredNative((read.Function, 1))
                || ReadRetainedStream(producer) is not { Read: { Module: null, DynamicRemote: false } consume }
                || !localFunctions.TryGetValue((consume.Function, 2), out var reader)
                || !ProvesStructuralValue(reader, -1, new RequiredTuple(2)))
            {
                return false;
            }

            int success = Label();
            int leave = Label();
            int invalid = Label();
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(1, 0);
            var at = EmitBranchCall(read, location);
            owner.Op(IsTaggedTuple, LabelTag, leave);
            owner.EmitTypedRegister(0, TupleTypeBits);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.LiteralOperand(ok);
            owner.EmitTuplePart(0, 1, 0);
            Call(convert.Module, convert.Function, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            EmitBranchCall(write, at);
            EmitCheckedPairSelector(failed, success, invalid);
            EmitContextError(
                failure,
                0,
                null,
                1
            );
            Mark(success);
            owner.EmitAtomTest(0, done.Name, invalid);
            Mark(leave);
            owner.EmitFrameReturn(1);
            Mark(invalid);
            EmitCaseEnd(null);

            return true;
        }

        private sealed record RetainedStream(
            Expr.Case Choice,
            Expr.Call Open,
            Term Mode,
            Atom Ok,
            Atom Error,
            Expr.Call Read,
            Expr.Call Close,
            Atom Closed,
            Atom Failed,
            ContextError OpenError,
            ContextError CloseError
        );

        private RetainedStream? ReadRetainedStream(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Case
                    {
                        Value: Expr.Call
                        { Arguments: [Expr.Variable source, var mode] } open, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom ok }, Erlang.Pattern.Variable file] }],
                            Body: Expr.Sequence
                            {
                                Items: [
                                Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: Expr.Call read },
                                Expr.Case
                                {
                                    Value: Expr.Call close, Clauses: [
                                    { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom done }], Body: Expr.Variable kept },
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                                        {
                                            Items: [
                                        Erlang.Pattern.Literal { Value: Atom failed }, Erlang.Pattern.Variable reason]
                                        }], Body: var error
                                    }]
                                }]
                            }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                            Erlang.Pattern.Literal { Value: Atom rejected }, Erlang.Pattern.Variable why]
                            }], Body: var fallback
                        }]
                    } choice
                }]
                || !DistinctBindings(
                    input,
                    file,
                    result,
                    reason
                ) || !DistinctBindings(input, why)
                || input.Name != source.Name || kept.Name != result.Name || ok.Equals(rejected)
                || !MatchesVariables(read.Arguments, file, input) || !MatchesVariables(close.Arguments, file)
                || !AttributeLiteral.TryNormalizeConstant(mode, out var option) || !TryResolveOrdinaryCallTarget(open, out _)
                || !TryResolveOrdinaryCallTarget(read, out _) || !TryResolveOrdinaryCallTarget(close, out _)
                || ReadContextError(fallback, input, why) is not { } openError || ReadContextError(error, input, reason) is not { } closeError)
            {
                return null;
            }

            return new(
                choice,
                open,
                option,
                ok,
                rejected,
                read,
                close,
                done,
                failed,
                openError,
                closeError
            );
        }

        private bool TryEmitRetainedStream(FunctionDefinition function)
        {
            if (ReadRetainedStream(function) is not { } plan)
            {
                return false;
            }

            int opened = Label();
            int done = Label();
            int rejected = Label();
            int invalid = Label();
            int bad = Label();
            EmitBranchFrame(1, 1);
            owner.EmitConstant(plan.Mode, 1);
            var at = EmitBranchCall(plan.Open, location);
            EmitTupleArityGuard(0, 2, bad);
            owner.EmitTuplePart(0, 0, 1);
            SaveRequestField(0, 1, 0);
            EmitTagPair(
                1,
                plan.Ok,
                opened,
                plan.Error,
                rejected,
                bad
            );
            Mark(opened);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(0, 0);
            at = EmitBranchCall(plan.Read, at);
            owner.Op(Swap, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            EmitBranchCall(plan.Close, at);
            EmitCheckedPairSelector(plan.Failed, done, invalid);
            EmitContextError(
                plan.CloseError,
                1,
                null,
                2
            );
            Mark(done);
            owner.EmitAtomTest(0, plan.Closed.Name, invalid);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(2);
            Mark(rejected);
            EmitContextError(
                plan.OpenError,
                1,
                0,
                2
            );
            Mark(invalid);
            EmitCaseEnd(null);
            Mark(bad);
            EmitCaseEnd(CaseSourceLocation(plan.Choice));

            return true;
        }

        private bool TryEmitRequestEncoding(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable context],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable mode, Value: Expr.Call setup },
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable response, Value: Expr.Call
                            {
                                Arguments: [
                        Expr.Variable channel, Expr.Tuple payload]
                            } request
                        },
                    Expr.Case
                        {
                            Value: Expr.Variable selector, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom yes }, Erlang.Pattern.Variable data,
                            Erlang.Pattern.Variable unused]
                                }], Body: Expr.Case
                                {
                                    Value: Expr.Call parse, Clauses: [
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom ok }, Erlang.Pattern.Variable value] }],
                                        Body: Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable item] }
                                    },
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                                        {
                                            Items: [
                                    Erlang.Pattern.Literal { Value: Atom error }, Erlang.Pattern.Variable why]
                                        }], Body: var failure
                                    }]
                                }
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom no },
                            Erlang.Pattern.Variable a, Erlang.Pattern.Variable b]
                                }], Body: var failed
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom eof },
                            Erlang.Pattern.Variable any]
                                }], Body: var end
                            }]
                        } choice]
                    }
                }]
                || !DistinctBindings(
                    input,
                    context,
                    mode,
                    response,
                    data,
                    value
                ) || !DistinctBindings(
                    input,
                    context,
                    mode,
                    response,
                    data,
                    why
                )
                || !IndependentVariables(
                    [unused],
                    input,
                    context,
                    mode,
                    response,
                    data,
                    value
                )
                || !IndependentVariables(
                    [unused],
                    input,
                    context,
                    mode,
                    response,
                    data,
                    why
                )
                || !IndependentVariables(
                    [a, b],
                    input,
                    context,
                    mode,
                    response
                ) || !IndependentVariables(
                    [any],
                    input,
                    context,
                    mode,
                    response
                )
                || !MatchesVariables(setup.Arguments, input) || !MatchesVariables(parse.Arguments, data) || yes.Equals(no) || ok.Equals(error)
                || channel.Name != input.Name || selector.Name != response.Name || !tag.Value.Equals(ok) || value.Name != item.Name
                || !TryResolveOrdinaryCallTarget(setup, out _) || !TryResolveOrdinaryCallTarget(request, out _) || !TryResolveOrdinaryCallTarget(parse, out _)
                || ReadContextError(failure, context, why) is not { } invalid || ReadContextError(failed, context, null) is not { } missing
                || !missing.Equals(ReadContextError(end, context, null)))
            {
                return false;
            }

            var parts = new List<Term?>();
            foreach (var field in payload.Items)
            {
                if (field is Expr.Variable v && v.Name == mode.Name)
                {
                    parts.Add(null);
                }
                else if (AttributeLiteral.TryNormalizeConstant(field, out var term))
                {
                    parts.Add(term);
                }
                else
                {
                    return false;
                }
            }

            int wide = Label();
            int success = Label();
            int parsed = Label();
            int bad = Label();
            int narrow = Label();
            int shared = Label();
            int unparsed = Label();
            int malformed = Label();
            EmitBranchFrame(2, 0);
            var at = EmitBranchCall(setup, location);
            EmitOwnedRecordHeap(parts.Count + 1, 1);
            owner.EmitTupleHeader(XRegisterTag, parts.Count, 1);
            foreach (var field in parts)
            {
                if (field is null)
                {
                    owner.Operand(XRegisterTag, 0);
                }
                else
                {
                    owner.LiteralOperand(field);
                }
            }

            ReloadOutgoingY(1, 0);
            owner.EmitSlotKills([1]);
            at = EmitBranchCall(request, at);
            owner.EmitTupleArityDispatch(malformed, [(2, narrow), (3, wide)]);
            Mark(wide);
            owner.EmitTuplePart(0, 0, 1);
            EmitTagPair(
                1,
                yes,
                success,
                no,
                shared,
                malformed
            );
            Mark(success);
            owner.EmitTuplePart(0, 1, 0);
            EmitBranchCall(parse, at);
            EmitTupleArityGuard(0, 2, unparsed);
            owner.EmitTuplePart(0, 0, 1);
            EmitTagPair(
                1,
                ok,
                parsed,
                error,
                bad,
                unparsed
            );
            Mark(parsed);
            owner.EmitFrameReturn(2);
            Mark(bad);
            EmitContextError(
                invalid,
                0,
                null,
                2
            );
            Mark(narrow);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitAtomTest(1, eof.Name, malformed);
            Mark(shared);
            EmitContextError(
                missing,
                0,
                null,
                2,
                noReason: true
            );
            Mark(unparsed);
            EmitCaseEnd(null);
            Mark(malformed);
            EmitCaseEnd(CaseSourceLocation(choice));

            return true;
        }
    }
}
