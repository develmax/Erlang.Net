using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Normalize a resumption to a literal prefix, one saved value, one computed
        // value, and zero or more uses of a single limit. All live inputs must be
        // explicit, since the conversion may overwrite the entire X register bank.
        private sealed record ResumePayload(
            Atom Module,
            Atom Handler,
            Term[] Prefix,
            EntryCall[] Convert,
            int Repeats,
            AlignedAppend? Payload
        );

        private ResumePayload? ReadResumePayload(
            Expr expression,
            Erlang.Pattern.Variable input,
            Erlang.Pattern.Variable length,
            Erlang.Pattern.Variable? append = null,
            Erlang.Pattern.Variable? limit = null
        )
        {
            if (expression is not Expr.Tuple
                {
                    Items: [
                Expr.Literal { Value: Atom module }, Expr.Literal { Value: Atom handler },
                Expr.List { Items: var items, Tail: null }]
                })
            {
                return null;
            }

            int end = items.Count;
            while (limit is not null && end > 0 && items[end - 1] is Expr.Variable use && use.Name == limit.Name)
            {
                end--;
            }

            if (end < 2 || ReadProjectionChain(items[end - 1], length.Name) is not { } convert)
            {
                return null;
            }

            var prefix = new Term[end - 2];
            for (int i = 0; i < prefix.Length; i++)
            {
                if (!TryFoldSourceConstant(items[i], out var value))
                {
                    return null;
                }

                prefix[i] = value;
            }

            AlignedAppend? binary = null;
            if (append is null)
            {
                if (items[end - 2] is not Expr.Variable value || input.Name != value.Name)
                {
                    return null;
                }
            }
            else
            {
                binary = ReadAlignedAppend(items[end - 2], input, append);
                if (binary is null)
                {
                    return null;
                }
            }

            return new(
                module,
                handler,
                prefix,
                convert,
                items.Count - end,
                binary
            );
        }

        private void EmitResumePayload(
            ResumePayload plan,
            int output,
            int input,
            int? limit = null,
            int extra = 0
        )
        {
            EmitOwnedRecordHeap(4 + ConsHeapWords * (plan.Prefix.Length + 2 + plan.Repeats) + extra, 1);
            int? tail = null;
            for (int i = 0; i < plan.Repeats; i++)
            {
                EmitBranchCons(() => owner.Operand(YRegisterTag, limit!.Value), tail, 1);
                tail = 1;
            }

            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), tail, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, input), 0, 0);
            foreach (var term in plan.Prefix.Reverse())
            {
                EmitBranchCons(() => owner.LiteralOperand(term), 0, 0);
            }

            owner.EmitTupleHeader(XRegisterTag, 3, output);
            owner.LiteralOperand(plan.Module);
            owner.LiteralOperand(plan.Handler);
            owner.Operand(XRegisterTag, 0);
        }

        private void EmitScanByteSelect(int register, int failure, params (byte Value, int Target)[] arms)
        {
            owner.instructions.WriteByte(SelectValue);
            owner.EmitTypedRegister(
                register,
                IntegerTypeBits,
                byte.MinValue,
                byte.MaxValue
            );
            owner.Operand(LabelTag, failure);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, arms.Length * 2);
            foreach (var (key, target) in arms.OrderBy(pair => pair.Value))
            {
                owner.LiteralOperand(Term.I(key));
                owner.Operand(LabelTag, target);
            }
        }

        private EntryCall[]? ReadConfiguredProjection(Expr expression, string input, out Term option)
        {
            option = null!;
            var calls = new List<EntryCall>();
            while (expression is Expr.Call { Arguments: [var inner] } call
                && TryResolveOrdinaryCallTarget(call, out var module))
            {
                calls.Add(new(
                    call,
                    module,
                    [],
                    []
                ));
                expression = inner;
            }

            if (expression is not Expr.Call { Arguments: [Expr.Variable value, var configuration] } source
                || value.Name != input || !TryResolveOrdinaryCallTarget(source, out var target)
                || !TryFoldSourceConstant(configuration, out var literal))
            {
                return null;
            }

            option = literal;
            calls.Add(new(
                source,
                target,
                [],
                []
            ));
            calls.Reverse();

            return calls.ToArray();
        }

        private static Erlang.Pattern.Variable? ReadFinalTupleValue(Pattern pattern, int arity)
        {
            return pattern is Erlang.Pattern.Tuple tuple && tuple.Items.Count == arity
                && tuple.Items.SkipLast(1).All(IsEffectWildcard) && tuple.Items[^1] is Erlang.Pattern.Variable value
                && !IsWildcard(value) ? value : null;
        }

        private sealed record ScanFork(
            byte Key,
            Expr.Call Update,
            Expr.Call Next,
            Atom Module,
            Atom Handler,
            Term Empty
        );

        private ScanFork? ReadScanFork(Clause row)
        {
            if (row is not
                {
                    Guard: null,
                    Patterns: [var pattern, Erlang.Pattern.Variable collected, Erlang.Pattern.Variable count, AliasPattern alias],
                    Body: Expr.Call
                    {
                        Arguments: [
                        Expr.Variable suffix, Expr.Call { Arguments: [Expr.Variable upper, Expr.Variable current] } update,
                        Expr.Variable retained, Expr.Tuple
                        {
                            Items: [
                            Expr.Literal { Value: Atom module }, Expr.Literal { Value: Atom handler },
                            Expr.List { Items: [var empty, Expr.Variable items, Expr.Variable n, Expr.Variable tuple], Tail: null }]
                        }]
                    } next
                }
                || ReadAlignedPrefix(pattern) is not ([var key], var tail)
                || !TryReadPatternAlias(alias, out var context, out var shape)
                || ReadFinalTupleValue(shape, 4) is not { } limit
                || !DistinctBindings(
                    tail,
                    collected,
                    count,
                    context,
                    limit
                )
                || suffix.Name != tail.Name || upper.Name != limit.Name || current.Name != count.Name || retained.Name != limit.Name
                || !TryFoldSourceConstant(empty, out var literal)
                || items.Name != collected.Name || n.Name != count.Name || tuple.Name != context.Name
                || !HasOrdinaryClosedTryTarget(next) || !HasOrdinaryClosedTryTarget(update))
            {
                return null;
            }

            return new(
                key,
                update,
                next,
                module,
                handler,
                literal
            );
        }

        private void EmitScanFork(ScanFork fork, int resume)
        {
            EmitScanSuffix(
                4,
                0,
                6,
                XRegisterTag
            );
            owner.EmitTupleCheck(3, 4, resume);
            EmitFrameAllocation(4, 5);
            SaveOutgoingX(0, 1);
            SaveOutgoingX(3, 2);
            SaveOutgoingX(2, 3);
            SaveOutgoingX(1, 4);
            EmitRangeProjection(3, 3, 0);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            var at = EmitBranchCall(fork.Update, location);
            EmitOwnedRecordHeap(4 + 4 * ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 2), null, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 3), 1, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 4), 1, 1);
            EmitBranchCons(() => owner.LiteralOperand(fork.Empty), 1, 1);
            owner.EmitTupleHeader(XRegisterTag, 3, 3);
            owner.LiteralOperand(fork.Module);
            owner.LiteralOperand(fork.Handler);
            owner.Operand(XRegisterTag, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(1, 0);
            EmitPreparedFrameTail(new EntryCall(
                fork.Next,
                null,
                [],
                []
            ), at, 5);
        }

        private sealed record CheckedScanField(
            byte Key,
            byte Next,
            EntryCall[] Project,
            Term Option,
            Term Sentinel,
            Expr.Call Rebase,
            ResumePayload Payload,
            Expr.Call Complete,
            Expr.Call Overflow,
            Term LimitReason,
            Expr.Call Advance,
            Expr.Binary Increase,
            EntryCall[] Recover,
            Expr.Call Fail,
            Term BadInput
        );

        private CheckedScanField? ReadCheckedScanField(Clause row)
        {
            if (row is not
                {
                    Guard: null, Patterns: [AliasPattern alias, Erlang.Pattern.Variable items, Erlang.Pattern.Variable count,
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable upper, Erlang.Pattern.Variable body, Erlang.Pattern.Variable length, Erlang.Pattern.Variable limit] }],
                    Body: Expr.Try
                    {
                        Body: var projection, After: null,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal sentinel],
                            Body: Expr.Call
                            {
                                Arguments: [Expr.Variable original,
                                    Expr.Call { Arguments: [Expr.Variable total, Expr.Variable n] } rebase,
                                    Expr.Variable same, var payload]
                            } complete
                        },
                        {
                            Patterns: [Erlang.Pattern.Variable candidate],
                            Guard: Expr.Binary
                            {
                                Operator: ErlangOperators.Greater,
                                Left: Expr.Binary { Operator: ErlangOperators.Plus, Left: Expr.Variable size, Right: Expr.Variable arg },
                                Right: Expr.Variable bound
                            },
                            Body: Expr.Call { Arguments: [Expr.Literal reason, Expr.Variable maximum] } overflow
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Variable accepted],
                            Body: Expr.Call
                            {
                                Arguments: [Expr.Variable result, Expr.Variable suffix,
                                    Expr.Tuple
                                {
                                    Items: [Expr.Variable restored, Expr.Variable kept,
                                        Expr.Binary { Operator: ErlangOperators.Plus, Left: Expr.Variable amount, Right: Expr.Variable previous } increase,
                                        Expr.Variable saved]
                                }]
                            } advance
                        }],
                        Catches: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [var kind, var cause, var trace] }],
                                Body: Expr.Call { Arguments: [Expr.Literal bad, var fallback] } fail
                            }]
                    }
                }
                || !TryReadPatternAlias(alias, out var input, out var shape)
                || ReadAlignedPrefix(shape) is not ([var key, var next], var tail)
                || !DistinctBindings(
                    input,
                    tail,
                    items,
                    count,
                    upper,
                    body,
                    length,
                    limit,
                    candidate
                )
                || !DistinctBindings(
                    input,
                    tail,
                    items,
                    count,
                    upper,
                    body,
                    length,
                    limit,
                    accepted
                )
                || ReadConfiguredProjection(projection, items.Name, out var option) is not { } project
                || original.Name != input.Name || total.Name != limit.Name || n.Name != count.Name || same.Name != limit.Name
                || ReadResumePayload(payload, body, length) is not { } continuation
                || size.Name != length.Name || arg.Name != candidate.Name || bound.Name != upper.Name || maximum.Name != upper.Name
                || result.Name != accepted.Name || suffix.Name != tail.Name || restored.Name != upper.Name || kept.Name != body.Name
                || amount.Name != accepted.Name || previous.Name != length.Name || saved.Name != limit.Name
                || !IsEffectWildcard(kind) || !IsEffectWildcard(cause) || !IsEffectWildcard(trace)
                || ReadProjectionChain(fallback, items.Name) is not { } recover
                || !HasOrdinaryClosedTryTarget(rebase) || !HasOrdinaryClosedTryTarget(complete)
                || !HasOrdinaryClosedTryTarget(overflow) || !HasOrdinaryClosedTryTarget(advance) || !HasOrdinaryClosedTryTarget(fail))
            {
                return null;
            }

            return new(
                key,
                next,
                project,
                option,
                sentinel.Value,
                rebase,
                continuation,
                complete,
                overflow,
                reason.Value,
                advance,
                increase,
                recover,
                fail,
                bad.Value
            );
        }

        private void EmitCheckedScanField(
            CheckedScanField plan,
            int restore,
            int compare,
            int advance,
            int handler
        )
        {
            EmitScanByteMatch(
                4,
                plan.Next,
                restore,
                7
            );
            owner.EmitTupleCheck(3, 4, restore);
            EmitFrameAllocation(8, 7);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(7, 1);
            for (int i = 3; i >= 0; i--)
            {
                SaveOutgoingX(i, 5 - i);
            }

            owner.Op(TryEnter, YRegisterTag, 6);
            owner.Operand(LabelTag, handler);
            owner.MoveToX0(XRegisterTag, 1);
            owner.EmitConstant(plan.Option, 1);
            var at = EmitProjectionChain(plan.Project);
            owner.Op(TryEnd, YRegisterTag, 6);

            // The handler consumes the input list. Its slot and the try tag
            // become available only on the success edge of try_end.
            Project(1, 6);
            Project(2, 4);
            Project(3, 0);
            owner.Op(ExactEqualTest, LabelTag, compare);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(plan.Sentinel);
            ReloadOutgoingY(3, 1);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                3
            );
            EmitRangeTrim(3, 4);
            ReloadOutgoingY(0, 0);
            var updated = EmitBranchCall(plan.Rebase, at);
            owner.Op(Swap, YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            updated = EmitProjectionChain(plan.Payload.Convert, updated);
            EmitResumePayload(plan.Payload, 3, 3);
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(2, 0);
            EmitPreparedFrameTail(new EntryCall(
                plan.Complete,
                null,
                [],
                []
            ), updated, 4);

            Mark(compare);
            owner.EmitTuplePart(
                2,
                0,
                1,
                YRegisterTag
            );
            EmitCheckedArithmetic(ErlangOperators.Plus, 2, advance);
            owner.Operand(YRegisterTag, 4);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 2);
            owner.Op(IsLess, LabelTag, advance);
            owner.Operand(XRegisterTag, 1);
            owner.EmitTypedRegister(2, NumberTypeBits);
            owner.EmitConstant(plan.LimitReason, 0);
            EmitPreparedFrameTail(new EntryCall(
                plan.Overflow,
                null,
                [],
                []
            ), at, 7);

            Mark(advance);
            owner.EmitArithmeticLine(plan.Increase.SourceLine, ref at);
            EmitCheckedArithmetic(ErlangOperators.Plus, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 4);
            owner.Operand(XRegisterTag, 2);
            EmitOwnedRecordHeap(5, 3);
            owner.EmitTupleHeader(XRegisterTag, 4, 2);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(YRegisterTag, 6);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(YRegisterTag, 0);
            ReloadOutgoingY(1, 1);
            EmitPreparedFrameTail(new EntryCall(
                plan.Advance,
                null,
                [],
                []
            ), at, 7);

            Mark(handler);
            owner.Op(TryCase, YRegisterTag, 6);
            ReloadOutgoingY(4, 0);
            EmitRangeTrim(7, 0);
            var recovered = EmitProjectionChain(plan.Recover);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(plan.BadInput, 0);
            EmitPreparedFrameTail(new EntryCall(
                plan.Fail,
                null,
                [],
                []
            ), recovered, 0);

            void Project(int field, int slot)
            {
                owner.Op(GetTupleElement, YRegisterTag, 2);
                owner.Operand(BeamWire.UnsignedTag, field);
                owner.Operand(YRegisterTag, slot);
            }
        }

        private bool TryEmitCheckedFieldScanner(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Patterns: [var unused, var skipped, Erlang.Pattern.Variable current, var context],
                    Guard: Expr.Binary { Operator: ErlangOperators.Greater, Left: Expr.Variable lhs, Right: Expr.Variable rhs },
                    Body: Expr.Call { Arguments: [Expr.Literal error, Expr.Variable upper] } report
                },
                var blank, var projected, var fork, var partial,
                {
                    Guard: null, Patterns: [BitPattern { Segments: [var first, var last] }, Erlang.Pattern.Variable list,
                        Erlang.Pattern.Variable count, Erlang.Pattern.Variable state],
                    Body: Expr.Call
                    {
                        Arguments: [
                        Expr.Variable suffix, Expr.List { Items: [Expr.Variable head], Tail: Expr.Variable previous },
                        Expr.Binary { Operator: ErlangOperators.Plus, Left: Expr.Variable n, Right: Expr.Literal add } increase,
                        Expr.Variable saved]
                    } step
                }]
                || !IsEffectWildcard(unused) || !IsEffectWildcard(skipped)
                || ReadFinalTupleValue(context, 4) is not { } limit || !DistinctBindings(current, limit)
                || current.Name != lhs.Name || limit.Name != rhs.Name || upper.Name != limit.Name || !HasOrdinaryClosedTryTarget(report)
                || ReadScanResume(blank) is not { Prefix.Length: 0 } empty || ReadCheckedScanField(projected) is not { } field
                || ReadScanFork(fork) is not { } branch || branch.Key == field.Key
                || ReadScanResume(partial) is not { Prefix: [var key] } interrupted || key != field.Key
                || !IsByte(first.Specification) || first.Value is not Erlang.Pattern.Variable octet
                || ReadBinaryTailBinding(last) is not { } rest || !DistinctBindings(
                    octet,
                    rest,
                    list,
                    count,
                    state
                )
                || rest.Name != suffix.Name || octet.Name != head.Name || list.Name != previous.Name || count.Name != n.Name
                || state.Name != saved.Name || !HasOrdinaryClosedTryTarget(step) || step.Function != function.Name
                || !HasAlignedScannerCallers(function))
            {
                return false;
            }

            int failure = owner.nextLabel - 2;
            int scan = Label();
            owner.EmitTupleCheck(3, 4, scan);
            owner.EmitTuplePart(3, 3, 4);
            owner.Op(IsLess, LabelTag, scan);
            owner.Operand(XRegisterTag, 4);
            owner.Operand(XRegisterTag, 2);
            owner.MoveRegister(
                XRegisterTag,
                4,
                XRegisterTag,
                1
            );
            owner.EmitConstant(error.Value, 0);
            EmitRegisterTailTarget(report, 2);

            Mark(scan);
            EmitScanEntry(4, empty, failure);
            int separate = Label();
            int end = Label();
            int compare = Label();
            int advance = Label();
            int handler = Label();
            int restore = Label();
            int consume = Label();
            EmitScanByteSelect(
                5,
                consume,
                (field.Key, end),
                (branch.Key, separate)
            );
            Mark(separate);
            EmitScanFork(branch, consume);
            Mark(end);
            EmitCheckedScanField(
                field,
                restore,
                compare,
                advance,
                handler
            );
            Mark(restore);
            ResumeAtScanPosition(
                4,
                6,
                consume,
                interrupted
            );
            Mark(consume);
            EmitScanSuffix(
                4,
                0,
                6,
                XRegisterTag
            );
            var at = location;
            owner.EmitArithmeticLine(increase.SourceLine, ref at);
            EmitCheckedArithmetic(ErlangOperators.Plus, 6);
            owner.Operand(XRegisterTag, 2);
            owner.LiteralOperand(add.Value);
            owner.Operand(XRegisterTag, 2);
            EmitOwnedRecordHeap(ConsHeapWords, 6);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 5), 1, 1);
            EmitRegisterTailTarget(step, 4, at);

            return true;
        }
    }
}
