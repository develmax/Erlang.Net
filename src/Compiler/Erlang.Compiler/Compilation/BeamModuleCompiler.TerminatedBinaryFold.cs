using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ModeScan(
            FunctionDefinition Scan,
            Expr.Call Finish,
            Expr.Call Read,
            FunctionDefinition Reader,
            BitPatternSegment Field,
            Expr.Call Collect,
            Atom Plain,
            Atom Mapped,
            Integer Low,
            Integer High,
            Integer Offset,
            Expr.Binary Subtract,
            Expr.Call Throw,
            Term Reason
        );

        private ModeScan? ReadModeScan(FunctionDefinition scan)
        {
            if (scan.Arity != 3 || scan.IsInlineFailure || owner.IsDeclaredNative((scan.Name, scan.Arity))
                || scan.Clauses is not [
                {
                    Guard: null, Patterns: [BitPattern { Segments.Count: 0 }, var unused, Pattern.Variable collected],
                    Body: Expr.Call { Arguments: [Expr.Variable all] } finish
                },
                {
                    Guard: null, Patterns: [Pattern.Variable bytes, Pattern.List { Items: [Pattern.Variable head], Tail: Pattern.Variable rest }, Pattern.Variable acc],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match
                        {
                            Pattern: Pattern.Tuple { Items: [Pattern.Variable item, Pattern.Variable remaining] },
                            Value: Expr.Call { Arguments: [Expr.Variable source, Expr.Variable option, var seed] } read
                        },
                    Expr.If
                        {
                            Clauses: [
                            { Guard: Expr.Binary { Operator: ErlangOperators.ExactEqual, Left: Expr.Variable test, Right: var empty }, Body: Expr.Call repeat },
                            { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: Expr.Call advance }]
                        }]
                    }
                }]
                || !IndependentOf(unused, collected) || IsWildcard(collected) || all.Name != collected.Name
                || !BindActionCall(ref finish) || !DistinctBindings(
                    bytes,
                    head,
                    rest,
                    acc,
                    item,
                    remaining
                )
                || bytes.Name != source.Name || head.Name != option.Name || !Empty(seed) || !Empty(empty) || test.Name != rest.Name
                || !Continues(
                    repeat,
                    true,
                    remaining,
                    head,
                    rest,
                    item,
                    acc
                ) || !Continues(
                    advance,
                    false,
                    remaining,
                    head,
                    rest,
                    item,
                    acc
                )
                || DirectiveTarget(read) is not { IsInlineFailure: false } reader || reader.Name == scan.Name
                || reader.Clauses is not [
                {
                    Guard: null, Patterns: [BitPattern { Segments: [var field, var tail] }, Pattern.Variable mode, Pattern.Variable buffer],
                    Body: Expr.If
                    {
                        Clauses: [
                        {
                            Guard: Expr.Binary { Operator: ErlangOperators.ExactEqual, Left: Expr.Variable value, Right: Expr.Literal { Value: Integer zero } },
                            Body: Expr.Tuple { Items: [Expr.Call { Arguments: [Expr.Variable input] } collect, Expr.Variable suffix] }
                        },
                        {
                            Guard: Expr.Binary { Operator: ErlangOperators.ExactEqual, Left: Expr.Variable keep, Right: Expr.Literal { Value: Atom plain } },
                            Body: Expr.Call copy
                        },
                        {
                            Guard: Expr.Binary { Operator: ErlangOperators.ExactEqual, Left: Expr.Variable map, Right: Expr.Literal { Value: Atom mapped } },
                            Body: Expr.Sequence
                            {
                                Items: [
                            Expr.Match
                                {
                                    Pattern: Pattern.Variable changed, Value: Expr.If
                                    {
                                        Clauses: [
                                        { Guard: { } range, Body: Expr.Binary { Operator: ErlangOperators.Minus, Left: Expr.Variable number, Right: var delta } subtract },
                                        { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: Expr.Variable unchanged }]
                                    }
                                },
                            Expr.Call convert]
                            }
                        }]
                    }
                },
                {
                    Guard: null, Patterns: [BitPattern { Segments.Count: 0 }, var missing, var ignored],
                    Body: Expr.Call { Function: AutoImportNames.Throw, DynamicRemote: false, Arguments: [var reason] } error
                }]
                || ReadCursorBitWidth(field) != BitSyntaxDefaults.BinaryUnit || field.Value is not Pattern.Variable octet
                || ReadCursorByteTail(tail) is not { } next || !DistinctBindings(
                    octet,
                    next,
                    mode,
                    buffer,
                    changed
                )
                || value.Name != octet.Name || zero.Value != 0 || input.Name != buffer.Name || suffix.Name != next.Name
                || !BindActionCall(ref collect) || mode.Name != keep.Name || mode.Name != map.Name || mapped.Name == plain.Name
                || !Consumes(
                    copy,
                    reader,
                    next,
                    mode,
                    octet,
                    buffer
                ) || !Consumes(
                    convert,
                    reader,
                    next,
                    mode,
                    changed,
                    buffer
                )
                || PredicateConjuncts(range).ToArray() is not [
                    Expr.Binary { Operator: ErlangOperators.GreaterOrEqual, Left: Expr.Variable lower, Right: Expr.Literal { Value: Integer low } },
                    Expr.Binary { Operator: ErlangOperators.LessOrEqual, Left: Expr.Variable upper, Right: Expr.Literal { Value: Integer high } }]
                || lower.Name != octet.Name || upper.Name != octet.Name || low.Value <= 0 || high.Value > byte.MaxValue || low.Value > high.Value
                || number.Name != octet.Name || unchanged.Name != octet.Name || !TryFoldSourceConstant(delta, out var offset) || offset is not Integer shift
                || !IndependentOf(missing, ignored) || !owner.ResolvesErlangBif(error) || !TryFoldSourceConstant(reason, out var message))
            {
                return null;
            }

            // Induct over the two closed loops. Every external seed must
            // supply a binary and a proper, nonempty list of known atoms.
            // Advancing removes a head only on the nonempty suffix edge.
            bool seeded = false;
            if (!HasOnlyLocalCalls(reader, 3, (_, site) => ReferenceEquals(site, read) || ReferenceEquals(site, copy) || ReferenceEquals(site, convert))
                || !HasOnlyLocalCalls(scan, 3, IsSeedOrBackEdge) || !seeded)
            {
                return null;
            }

            return new(
                scan,
                finish,
                read,
                reader,
                field,
                collect,
                plain,
                mapped,
                low,
                high,
                shift,
                subtract,
                error,
                message
            );

            bool IsSeedOrBackEdge(FunctionDefinition caller, Expr.Call site)
            {
                if (ReferenceEquals(site, repeat) || ReferenceEquals(site, advance))
                {
                    return true;
                }

                if (caller.Arity != 2 || caller.Clauses is not [
                    {
                        Patterns: [Pattern.Variable binary, Pattern.Variable options], Guard: { } guard, Body: Expr.Call direct
                    }]
                    || !ReferenceEquals(direct, site) || !DistinctBindings(binary, options)
                    || site.Arguments is not [Expr.Variable first, Expr.Variable second, _]
                    || first.Name != binary.Name || second.Name != options.Name
                    || !PredicateConjuncts(guard).Any(g => g is Expr.Call
                    {
                        DynamicRemote: false, Function: AutoImportNames.IsBinary,
                        Arguments: [Expr.Variable tested]
                    } check && tested.Name == binary.Name && owner.ResolvesErlangBif(check))
                    || !HasOnlyLocalCalls(caller, caller.Arity, (_, start) => HasModes(start.Arguments[1], plain, mapped)))
                {
                    return false;
                }

                seeded = true;

                return true;
            }

            static bool HasModes(Expr expression, Atom first, Atom second)
            {
                if (!TryFoldSourceConstant(expression, out var list) || list is not Cons)
                {
                    return false;
                }

                while (list is Cons cell)
                {
                    if (cell.Head is not Atom atom || atom.Name != first.Name && atom.Name != second.Name)
                    {
                        return false;
                    }

                    list = cell.Tail;
                }

                return list is Nil;
            }

            static bool Empty(Expr expression) => TryFoldSourceConstant(expression, out var term) && term is Nil;

            static bool IndependentOf(Pattern a, Pattern b) =>
                (IsEffectWildcard(a) || a is Pattern.Variable) && (IsEffectWildcard(b) || b is Pattern.Variable)
                && (IsEffectWildcard(a) || IsEffectWildcard(b) || a is Pattern.Variable x && b is Pattern.Variable y && x.Name != y.Name);

            bool Continues(
                Expr.Call call,
                bool reuse,
                Pattern.Variable bytes,
                Pattern.Variable head,
                Pattern.Variable rest,
                Pattern.Variable value,
                Pattern.Variable acc
            ) =>
                call is
                {
                    Module: null, DynamicRemote: false, Arguments: [Expr.Variable data, var options,
                    Expr.List { Items: [Expr.Variable part], Tail: Expr.Variable tail }]
                }
                && call.Function == scan.Name && data.Name == bytes.Name && part.Name == value.Name && tail.Name == acc.Name
                && (reuse ? options is Expr.List { Items: [Expr.Variable current], Tail: null } && current.Name == head.Name
                    : options is Expr.Variable other && other.Name == rest.Name);

            static bool Consumes(
                Expr.Call call,
                FunctionDefinition target,
                Pattern.Variable bytes,
                Pattern.Variable mode,
                Pattern.Variable item,
                Pattern.Variable acc
            ) =>
                call is
                {
                    Module: null, DynamicRemote: false, Arguments: [Expr.Variable data, Expr.Variable option,
                    Expr.List { Items: [Expr.Variable part], Tail: Expr.Variable tail }]
                }
                && call.Function == target.Name && data.Name == bytes.Name && part.Name == item.Name && tail.Name == acc.Name && option.Name == mode.Name;
        }

        private bool TryEmitModeScan(FunctionDefinition function)
        {
            if (function.Arity != 3 || function.Clauses is not [{ Patterns: [BitPattern first, _, _] }, _]
                || recursiveClosure is not null || !CanUseEntryTypeFacts() || owner.receiveScratchRegisters is not null)
            {
                return false;
            }

            if (first.Segments.Count == 0)
            {
                if (ReadModeScan(function) is not { } loop)
                {
                    return false;
                }

                EmitModeScan(loop);

                return true;
            }

            if (first.Segments.Count != 2 || function.Clauses[0].Body is not Expr.If { Clauses.Count: 3 })
            {
                return false;
            }

            foreach (var caller in localFunctions.Values)
            {
                if (caller.Clauses is [_, { Body: Expr.Sequence { Items: [Expr.Match { Value: Expr.Call site }, _] } }]
                    && site.Function == function.Name && ReadModeScan(caller) is { } plan)
                {
                    EmitModeReader(plan);

                    return true;
                }
            }

            return false;
        }

        private void EmitModeScan(ModeScan plan)
        {
            int loop = entries[(plan.Scan.Name, 3)];
            int step = Label();
            int advance = Label();
            owner.Op(ExactEqualTest, LabelTag, step);
            owner.EmitTypedRegister(0, MatchableTypeBits, unit: BitSyntaxDefaults.BinaryUnit);
            owner.LiteralOperand(new BitString([]));
            owner.MoveToX0(XRegisterTag, 2);
            EmitPreparedTail(plan.Finish, location);

            Mark(step);
            EmitFrameAllocation(3, 3);
            SaveOutgoingX(2, 2);
            owner.EmitListParts(
                1,
                YRegisterTag,
                1,
                YRegisterTag,
                0
            );
            owner.EmitConstant(Nil.Value, 2);
            ReloadOutgoingY(1, 1);
            EmitBranchCall(plan.Read, location);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            owner.Op(IsNil, LabelTag, advance);
            owner.EmitTypedRegister(0, ProperListTypeBits, registerTag: YRegisterTag);
            EmitOwnedRecordHeap(2 * ConsHeapWords, 2);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 1), null, 2);
            AppendItem(1);
            owner.Op(Swap, XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            EmitTailLocal(loop, 3, 3);

            Mark(advance);
            EmitOwnedRecordHeap(ConsHeapWords, 2);
            AppendItem(2);
            ReloadOutgoingY(0, 1);
            EmitTailLocal(loop, 3, 3);

            void AppendItem(int result)
            {
                owner.Op(PutList, XRegisterTag, 1);
                owner.Operand(YRegisterTag, 2);
                owner.Operand(XRegisterTag, result);
            }
        }

        private void EmitModeReader(ModeScan plan)
        {
            int loop = entries[(plan.Reader.Name, 3)];
            int nonzero = Label();
            int mapped = Label();
            int outside = Label();
            int join = Label();
            int missing = Label();
            owner.Op(StartBinaryMatchKnown, AtomTag, owner.Intern("no_fail"));
            owner.Operand(BeamWire.UnsignedTag, 3);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            EmitCursorExtract(
                0,
                missing,
                plan.Field,
                BitSyntaxDefaults.BinaryUnit,
                3,
                3
            );
            owner.Op(ExactEqualTest, LabelTag, nonzero);
            owner.EmitTypedRegister(
                3,
                IntegerTypeBits,
                0,
                byte.MaxValue
            );
            owner.LiteralOperand(new Integer(0));

            // Keep the cursor across collection. Only the return needs
            // an actual binary, so all recursive edges reuse the cursor.
            EmitFrameAllocation(3, 1);
            SaveOutgoingX(0, 0);
            owner.MoveToX0(XRegisterTag, 2);
            EmitBranchCall(plan.Collect, location);
            owner.Op(GetBinaryTail, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(BeamWire.UnsignedTag, 1);
            EmitOwnedRecordHeap(3, 2);
            owner.EmitTagMatchTuple(0, (XRegisterTag, 0), (XRegisterTag, 1));
            owner.EmitFrameReturn(1);

            Mark(nonzero);
            owner.EmitAtomTest(
                1,
                plan.Plain.Name,
                mapped,
                AtomTypeBits
            );
            Continue(3, plan.Plain);

            Mark(mapped);
            owner.Op(IsGreaterOrEqual, LabelTag, outside);
            owner.EmitTypedRegister(
                3,
                IntegerTypeBits,
                1,
                byte.MaxValue
            );
            owner.LiteralOperand(plan.Low);
            owner.Op(IsGreaterOrEqual, LabelTag, outside);
            owner.LiteralOperand(plan.High);
            owner.EmitTypedRegister(
                3,
                IntegerTypeBits,
                (long)plan.Low.Value,
                byte.MaxValue
            );
            var at = location;
            owner.EmitArithmeticLine(plan.Subtract.SourceLine, ref at);
            owner.Op(GcBifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 4);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.Minus, 2));
            owner.EmitTypedRegister(
                3,
                IntegerTypeBits,
                (long)plan.Low.Value,
                (long)plan.High.Value
            );
            owner.LiteralOperand(plan.Offset);
            owner.Operand(XRegisterTag, 1);
            JumpTo(join);

            Mark(outside);
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                1
            );
            Mark(join);
            Continue(1, plan.Mapped);

            Mark(missing);
            if (ReadLiteralRaise(plan.Throw) is { } failure)
            {
                EmitLiteralRaise(failure, null);
            }
            else
            {
                owner.EmitConstant(plan.Reason, 0);
                EmitPreparedTail(plan.Throw with { Module = ErlangModuleNames.Module }, location);
            }

            void Continue(int register, Atom mode)
            {
                EmitOwnedRecordHeap(ConsHeapWords, Math.Max(3, register + 1));
                EmitBranchCons(() => owner.Operand(XRegisterTag, register), 2, 2);
                owner.EmitConstant(mode, 1);
                EmitTailLocal(loop, 3, null);
            }
        }

        private bool TryEmitTerminatedBinaryFold(FunctionDefinition function, int failure)
        {
            if (TryEmitModeScan(function))
            {
                return true;
            }

            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Arity is not (2 or 3)
                || function.Clauses is not [{ Guard: null } terminal, { Guard: null } step]
                || terminal.Patterns[^2] is not BitPattern prefix
                || terminal.Patterns[^1] is not Erlang.Pattern.Variable accumulator
                || terminal.Body is not Expr.Tuple
                {
                    Items: [Expr.Call
                    {
                        Module: ListModuleNames.Module, Function: ListModuleNames.Reverse, DynamicRemote: false,
                        Arguments: [Expr.Variable items]
                    } reverse, Expr.Variable suffix]
                }
                || items.Name != accumulator.Name || !DistinctBindings(accumulator)
                || ReadIndefiniteBinaryEnd(prefix, suffix) is not { } ending
                || suffix.Name == accumulator.Name || !TryResolveOrdinaryCallTarget(reverse, out _)
                || step.Patterns[^2] is not Erlang.Pattern.Variable input
                || step.Patterns[^1] is not Erlang.Pattern.Variable saved
                || !DistinctBindings(input, saved)
                || !entries.TryGetValue((function.Name, function.Arity), out int loop))
            {
                return false;
            }

            int context = function.Arity - 2;
            Expr.Call read;
            bool open = false;
            if (context == 0)
            {
                if (step.Body is not Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable head, Erlang.Pattern.Variable tail] },
                            Value: Expr.Call { Arguments: [Expr.Variable bytes] } take
                        },
                            Expr.Call next
                        ]
                    }
                    || !DistinctBindings(
                        input,
                        saved,
                        head,
                        tail
                    ) || input.Name != bytes.Name
                    || !Advances(next, head, tail)
                    || DirectiveTarget(take) is not { } provider
                    || ReadPrimitiveBinaryProjection(provider) is not { } arm
                    || arm.Indefinite.Function != function.Name
                    || !IsMeasuredPrefixDispatch(localFunctions[(arm.Header.Function, 1)])
                    || !HasOnlyLocalCalls(
                        function,
                        2,
                        (caller, call) =>
                        caller.Name == provider.Name && ReferenceEquals(call, arm.Indefinite)
                        || caller.Name == function.Name && ReferenceEquals(call, next)
                    ))
                {
                    return false;
                }

                read = take;
            }
            else
            {
                if (terminal.Patterns[0] is not Erlang.Pattern.Variable ignored
                    || !IsWildcard(ignored) && (ignored.Name == accumulator.Name || ignored.Name == suffix.Name)
                    || step.Patterns[0] is not Erlang.Pattern.List { Items: [Erlang.Pattern.Variable key], Tail: Erlang.Pattern.Variable rest }
                    || step.Body is not Expr.Case
                    {
                        Value: Expr.Call
                        {
                            Arguments: [Expr.List { Items: [Expr.Variable tag], Tail: null }, Expr.Variable bytes]
                        } take,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable head, Erlang.Pattern.Variable tail] }],
                            Body: Expr.Call next
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom missing }],
                            Body: Expr.Call
                            {
                                Module: null, DynamicRemote: false,
                                Arguments: [Expr.Variable remaining, Expr.Variable original, Expr.Variable previous]
                            } skip
                        }
                        ]
                    }
                    || !DistinctBindings(
                        input,
                        saved,
                        key,
                        rest,
                        head,
                        tail
                    )
                    || key.Name != tag.Name || input.Name != bytes.Name
                    || next.Arguments is not [Expr.Variable after, _, _] || after.Name != rest.Name
                    || !Advances(next, head, tail)
                    || skip.Function != function.Name || remaining.Name != rest.Name
                    || original.Name != input.Name || previous.Name != saved.Name
                    || !HasBinaryOrMissingResult(take, missing))
                {
                    return false;
                }

                read = take;
                open = !HasBinaryDirectiveInput(function, 1);
            }

            int arity = function.Arity;
            int advance = Label();
            int source = context;
            int position = arity;
            int live = arity;
            int nonBinary = 0;
            if (open)
            {
                context = arity;
                position = source;
                live++;
                nonBinary = Label();
                owner.Op(StartBinaryMatch, LabelTag, nonBinary);
                owner.Operand(XRegisterTag, source);
                owner.Operand(BeamWire.UnsignedTag, arity);
                owner.Operand(XRegisterTag, context);
            }
            else
            {
                owner.Op(StartBinaryMatchKnown, AtomTag, owner.Intern("no_fail"));
                owner.Operand(BeamWire.UnsignedTag, arity);
                owner.Operand(XRegisterTag, context);
                owner.Operand(XRegisterTag, context);
            }

            owner.Op(GetBinaryPosition, XRegisterTag, context);
            owner.Operand(XRegisterTag, position);
            owner.Operand(BeamWire.UnsignedTag, live);
            EmitBitMatchHeader(
                context,
                advance,
                7,
                ending.Width,
                BitSyntaxDefaults.BitStringUnit
            );
            EmitFixedBitEquality(ending.Width, ending.Value);
            EmitFrameAllocation(live, 1);
            EmitFrameInitialization(0, 1);
            EmitSuffix(YRegisterTag, 0, live);
            owner.MoveRegister(
                XRegisterTag,
                arity - 1,
                XRegisterTag,
                0
            );
            EmitBranchCall(reverse, location);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTagMatchTuple(0, (XRegisterTag, 0), (YRegisterTag, 0));
            owner.EmitFrameReturn(1);

            Mark(advance);
            int absent = 0;
            int empty = 0;
            if (context == 0)
            {
                EmitFrameAllocation(3, 1);
                SaveOutgoingX(1, 0);
                Restore();
            }
            else
            {
                absent = Label();
                empty = Label();
                owner.EmitNonemptyList(0, empty);
                EmitFrameAllocation(4, 3, ConsHeapWords);
                SaveOutgoingX(context, 1);
                SaveOutgoingX(2, 2);
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    0
                );
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
                Restore();
                EmitSuffix(XRegisterTag, source, open ? live : 2);
            }

            EmitStep(true);
            if (context == 0)
            {
                return true;
            }

            Mark(empty);
            Restore();
            if (open)
            {
                EmitSuffix(XRegisterTag, source, live);
                JumpTo(failure);
                Mark(nonBinary);
                absent = Label();
                owner.EmitNonemptyList(0, failure);
                EmitFrameAllocation(arity, 3, ConsHeapWords);
                SaveOutgoingX(2, 1);
                SaveOutgoingX(1, 2);
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    0
                );
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
                EmitStep(false);

                return true;
            }

            EmitSuffix(XRegisterTag, 0, 3);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(Nil.Value, 0);
            JumpTo(failure);

            return true;

            void EmitStep(bool matched)
            {
                if (matched)
                {
                    EmitBranchCall(read, location);
                }
                else
                {
                    Call(read.Module, read.Function, read.Arguments.Count);
                }
                if (context != 0)
                {
                    owner.Op(IsTuple, LabelTag, absent);
                    owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
                }

                EmitOwnedRecordHeap(ConsHeapWords, 1);
                owner.EmitTuplePart(0, 0, 1);
                owner.Op(PutList, XRegisterTag, 1);
                owner.Operand(YRegisterTag, context == 0 ? 0 : matched ? 2 : 1);
                owner.Operand(XRegisterTag, arity - 1);
                owner.EmitTuplePart(0, 1, source);
                if (context == 0)
                {
                    EmitTailLocal(loop, arity: 2, frame: 1);

                    return;
                }

                ReloadOutgoingY(0, 0);
                EmitTailLocal(loop, arity: 3, frame: 3);
                Mark(absent);
                ReloadOutgoingY(1, matched ? 1 : 2);
                ReloadOutgoingY(2, matched ? 2 : 1);
                ReloadOutgoingY(0, 0);
                EmitTailLocal(loop, arity: 3, frame: 3);
            }

            bool Advances(Expr.Call call, Erlang.Pattern.Variable element, Erlang.Pattern.Variable remainder) =>
                call is { Module: null, DynamicRemote: false } && call.Function == function.Name
                && call.Arguments.Count == function.Arity && call.Arguments[^2] is Expr.Variable arg
                && arg.Name == remainder.Name && call.Arguments[^1] is Expr.List
                { Items: [Expr.Variable first], Tail: Expr.Variable prior }
                && first.Name == element.Name && prior.Name == saved.Name;

            void Restore()
            {
                owner.Op(SetBinaryPosition, XRegisterTag, context);
                owner.Operand(XRegisterTag, position);
            }

            void EmitSuffix(byte kind, int register, int live)
            {
                owner.Op(GetBinaryTail, XRegisterTag, context);
                owner.Operand(kind, register);
                owner.Operand(BeamWire.UnsignedTag, live);
            }
        }
    }
}
