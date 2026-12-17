using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record BoxedDescriptor(Term[] Prefix, Expr.Call Produce)
        {
            internal int HeapWords => Prefix.Length + 2;
        }

        private BoxedDescriptor? ReadBoxedDescriptor(Expr value, string? key)
        {
            if (value is not Expr.Tuple { Items: [.., Expr.List { Items: [.., Expr.Call produce] arguments, Tail: null }] items }
                || !IsZeroGuardBif(produce) || !owner.ResolvesErlangBif(produce)
                || arguments.Count != (key is null ? 1 : 2)
                || key is not null && (arguments[0] is not Expr.Variable first || first.Name != key))
            {
                return null;
            }

            var prefix = new List<Term>();
            foreach (var element in items.SkipLast(1))
            {
                if (!TryFoldSourceConstant(element, out var constant))
                {
                    return null;
                }
                prefix.Add(constant);
            }

            return new(prefix.ToArray(), produce);
        }

        private void EmitBoxedDescriptor(BoxedDescriptor descriptor, int destination)
        {
            owner.EmitTupleHeader(XRegisterTag, descriptor.Prefix.Length + 1, destination);
            foreach (var element in descriptor.Prefix)
            {
                owner.LiteralOperand(element);
            }
            owner.Operand(XRegisterTag, 1);
        }

        // Adjacent constructors may share a list suffix only when both BIF
        // operands are resolved, total and invariant between these uses.
        private Func<BeamSourceLocation, BeamSourceLocation>? ReadWrappedSplice(
            Expr.Call splice,
            Expr.If optional,
            string key,
            string list,
            Expr.RecordAccess input
        )
        {
            if (splice.Arguments is not [Expr.List
                {
                    Tail: null, Items: [
                        Expr.List { Items: [var first], Tail: null },
                        Expr.RecordAccess field,
                        Expr.List { Items: [var last], Tail: null }]
                }] || optional.Clauses is not [
                {
                    Patterns: [], Guard: Expr.RecordAccess flag,
                    Body: Expr.List { Items: [var extra], Tail: Expr.Variable suffix }
                },
                {
                    Patterns: [], Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                    Body: Expr.Variable unchanged
                }]
                || !TryResolveOrdinaryCallTarget(splice, out _) || suffix.Name != list || unchanged.Name != list
                || !IsSameRecordSlot(field, input) || !IsSameRecordSlot(flag, input)
                || ReadBoxedDescriptor(first, key) is not { } left || ReadBoxedDescriptor(last, key) is not { } right
                || left.Produce.Function != right.Produce.Function
                || ReadBoxedDescriptor(extra, null) is not { } prefix)
            {
                return null;
            }

            return previous =>
            {
                int no = Label();
                int joined = Label();
                const int argumentCells = 2;
                const int wrapperCells = 2;
                const int spliceCells = 3;
                EmitOwnedRecordHeap(left.HeapWords + right.HeapWords + (argumentCells + wrapperCells + spliceCells) * ConsHeapWords, 1);
                EmitZeroGuardBif(left.Produce.Function, 1);
                EmitSavedRecordField(2, field.Index, 2);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 1);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 1);
                EmitBoxedDescriptor(left, 3);
                EmitBoxedDescriptor(right, 1);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 1);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 1);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 2), 1, 1);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 3), null, 2);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 2), 1, 1);
                SaveOutgoingX(0, 1);
                owner.MoveToX0(XRegisterTag, 1);
                var at = EmitBranchCall(splice, previous);
                EmitSavedRecordField(2, flag.Index, 1);
                owner.EmitAtomTest(1, ErlangBooleanAtoms.True, no);
                EmitOwnedRecordHeap(prefix.HeapWords + 2 * ConsHeapWords, 1);
                EmitZeroGuardBif(prefix.Produce.Function, 1);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 1);
                EmitBoxedDescriptor(prefix, 1);
                EmitDigitCons(XRegisterTag, 1);
                SaveOutgoingX(0, 0);
                JumpTo(joined);
                Mark(no);
                SaveOutgoingX(0, 0);
                Mark(joined);

                return at;
            };
        }

        private bool HasAtomConversionExit(Expr.Call read) =>
            ReadClosedLocalExits(read) is { } exits && exits.All(value =>
                value is Expr.Literal { Value: Atom }
                || value is Expr.Call { Function: AutoImportNames.ListToAtom, Arguments.Count: 1 } call && owner.ResolvesErlangBif(call));

        private Func<BeamSourceLocation, BeamSourceLocation>? ReadComparedCallSuffix(
            Expr.Call read,
            Erlang.Pattern.Variable selector,
            Expr.If dispatch,
            Erlang.Pattern.Variable left,
            Erlang.Pattern.Variable right,
            Erlang.Pattern.Variable source
        )
        {
            if (dispatch.Clauses is not [
                {
                    Patterns: [], Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                        Left: Expr.Variable observed, Right: Expr.Variable input
                    },
                    Body: Expr.Call shortCall
                },
                {
                    Patterns: [], Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                    Body: Expr.Call longCall
                }]
                || observed.Name != selector.Name || input.Name != left.Name || !HasAtomConversionExit(read)
                || !MatchesVariables(shortCall.Arguments, right, source)
                || !MatchesVariables(
                    longCall.Arguments,
                    left,
                    right,
                    source
                )
                || !TryResolveOrdinaryCallTarget(shortCall, out _) || !TryResolveOrdinaryCallTarget(longCall, out _))
            {
                return null;
            }

            return previous =>
            {
                int unequal = Label();
                int done = Label();
                var at = EmitBranchCall(read, previous);
                owner.Op(ExactEqualTest, LabelTag, unequal);
                owner.EmitTypedRegister(0, AtomTypeBits);
                owner.Operand(YRegisterTag, 4);
                ReloadOutgoingY(2, 1);
                ReloadOutgoingY(3, 0);
                EmitFrameInitialization(3, 5);
                EmitBranchCall(shortCall, at);
                JumpTo(done);
                Mark(unequal);
                ReloadOutgoingY(2, 2);
                ReloadOutgoingY(3, 1);
                ReloadOutgoingY(4, 0);
                EmitFrameInitialization(3, 5);
                var last = EmitBranchCall(longCall, at);
                Mark(done);

                return last;
            };
        }

        private sealed record TimedProduct(
            Atom Message,
            Expr.RecordAccess Field,
            Expr.Binary Duration,
            Integer Scale,
            Atom Failure
        );

        private static bool IsSameRecordSlot(Expr.RecordAccess field, Expr.RecordAccess input) =>
            field.Value is Expr.Variable source && input.Value is Expr.Variable origin && source.Name == origin.Name
            && field.Name == input.Name && field.Arity == input.Arity && field.Index > 0 && field.Index < input.Arity;

        private static (List<TimedProduct> Stages, Atom Success)? ReadTimedProducts(
            Expr expression,
            string key,
            Atom failed,
            IReadOnlyDictionary<string, Expr.RecordAccess> fields
        )
        {
            var stages = new List<TimedProduct>();
            while (expression is Expr.Receive
                {
                    Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom message }, Erlang.Pattern.Variable input]
                        }],
                        Body: var next
                    }],
                    Timeout: Expr.Binary
                    {
                        Operator: ErlangOperators.Multiply, Left: Expr.Variable delay, Right: Expr.Literal { Value: Integer scale }
                    } duration,
                    After: Expr.Tuple { Items: [Expr.Literal { Value: Atom error }, Expr.Literal { Value: Atom reason }, Expr.Variable echo] }
                } && input.Name == key && echo.Name == key && error.Equals(failed)
                && fields.TryGetValue(delay.Name, out var field))
            {
                stages.Add(new(
                    message,
                    field,
                    duration,
                    scale,
                    reason
                ));
                expression = next;
            }

            return stages.Count > 0 && expression is Expr.Tuple { Items: [Expr.Literal { Value: Atom success }, Expr.Variable result] }
                && result.Name == key ? (stages, success) : null;
        }

        private void EmitTimedProducts(
            IReadOnlyList<TimedProduct> stages,
            Atom success,
            Atom failed,
            int done,
            int key,
            int source,
            int temporary
        )
        {
            var labels = new Stack<(int Scan, int Next, int Wait, Atom Reason)>();
            foreach (var stage in stages)
            {
                // Only the non-failing projection can move before removal.
                // The next timeout expression is evaluated after the previous
                // message is committed, and never along a timeout edge.
                EmitSavedRecordField(source, stage.Field.Index, 0);
                if (labels.Count > 0)
                {
                    owner.instructions.WriteByte(RemoveMessage);
                }
                if (stage.Duration.SourceLine > 0)
                {
                    owner.EmitLine(new(stage.Duration.PreprocessorFile ?? location.File, stage.Duration.SourceLine));
                }
                owner.Op(GcBifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, 1);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, stage.Duration.Operator, 2));
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(stage.Scale);
                owner.Operand(YRegisterTag, temporary);
                int scan = Label();
                int next = Label();
                int wait = Label();
                labels.Push((scan, next, wait, stage.Failure));
                Mark(scan);
                owner.Op(LoopReceive, LabelTag, wait);
                owner.Operand(XRegisterTag, 0);
                EmitDetailRecordTest(
                    0,
                    2,
                    stage.Message,
                    next
                );
                owner.EmitTuplePart(0, 1, 0);
                owner.Op(ExactEqualTest, LabelTag, next);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(YRegisterTag, key);
            }
            EmitOwnedRecordHeap(3, 0);
            owner.instructions.WriteByte(RemoveMessage);
            EmitEchoedProduct(success, key);
            SaveOutgoingX(0, temporary);
            JumpTo(done);
            while (labels.TryPop(out var edge))
            {
                Mark(edge.Next);
                owner.Op(LoopReceiveEnd, LabelTag, edge.Scan);
                Mark(edge.Wait);
                owner.Op(WaitTimeout, LabelTag, edge.Scan);
                owner.Operand(YRegisterTag, temporary);
                owner.instructions.WriteByte(ReceiveTimeout);
                EmitOwnedRecordHeap(4, 0);
                EmitEchoedProduct(failed, key, edge.Reason);
                SaveOutgoingX(0, temporary);
                JumpTo(done);
            }
        }

        // The joined value is a tagged pair or triple. Its width determines
        // the tag, while the equality test on the captured key remains.
        private Action<int>? ReadTimedContinuation(
            Expr.Case decision,
            string key,
            string result,
            Atom success,
            Atom failed,
            Expr.RecordAccess input,
            HashSet<string> scope
        )
        {
            if (decision is not
                {
                    Value: Expr.Variable selector,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom good }, Erlang.Pattern.Variable first]
                        }],
                        Body: var ignore
                    },
                    {
                        Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom bad }, Erlang.Pattern.Variable why, Erlang.Pattern.Variable second]
                        }],
                        Guard: Expr.Binary { Operator: ErlangOperators.AndAlso, Left: var test, Right: Expr.RecordAccess enabled },
                        Body: Expr.Call { Arguments: [Expr.Variable forwarded] } effect
                    },
                    { Guard: null, Patterns: [var skip], Body: var fallback }]
                } || selector.Name != result || !good.Equals(success) || !bad.Equals(failed)
                || first.Name != key || second.Name != key || forwarded.Name != key || !IsWildcard(skip)
                || !BindOnce(scope, why) || !IsSameRecordSlot(enabled, input)
                || ReadAllowedAtoms(test, why.Name) is not { Length: >= 2 } reasons
                || !TryFoldSourceConstant(ignore, out _) || !TryFoldSourceConstant(fallback, out _)
                || !TryResolveOrdinaryCallTarget(effect, out _))
            {
                return null;
            }

            return joined =>
            {
                int selected = Label();
                int finish = Label();
                Mark(joined);
                owner.Op(TestArity, LabelTag, finish);
                owner.Operand(YRegisterTag, 4);
                owner.Operand(BeamWire.UnsignedTag, 3);
                EmitSavedRecordField(4, 2, 0);
                owner.Op(ExactEqualTest, LabelTag, finish);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(YRegisterTag, 1);
                EmitSavedRecordField(4, 1, 0);
                EmitAtomMatrixSelection(
                    0,
                    finish,
                    reasons.Select(reason => (reason, selected)),
                    AtomTypeBits
                );
                Mark(selected);
                EmitSavedRecordField(2, enabled.Index, 0);
                owner.EmitAtomTest(0, ErlangBooleanAtoms.True, finish);
                ReloadOutgoingY(1, 0);
                EmitFrameInitialization(1, 3);
                EmitBranchCall(effect, location);
                Mark(finish);
                ReloadOutgoingY(4, 0);
                owner.EmitFrameReturn(5);
            };
        }

        private bool TryEmitTimedProductChain(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.SourceModule?.DeclaredNifs is { Count: > 0 }
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right, Erlang.Pattern.Variable record],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable key, Value: Expr.Call identify },
                        Expr.Match { Pattern: Erlang.Pattern.Variable list, Value: Expr.Call combine },
                        Expr.Match { Pattern: Erlang.Pattern.Variable augmented, Value: Expr.If optional },
                        Expr.Match { Pattern: Erlang.Pattern.Variable selector, Value: Expr.Call { Arguments: [] } read },
                        Expr.Match { Pattern: var unused, Value: Expr.If dispatch },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable initial, Value: Expr.RecordAccess { Value: Expr.Variable source } input
                        },
                        ..,
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable result, Value: Expr.Case
                            {
                                Value: Expr.Call probe,
                                Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom yes }],
                                    Body: Expr.Sequence { Items: [Expr.Case decision, Expr.Call trigger, Expr.Receive receive] }
                                },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom no }],
                                    Body: Expr.Tuple
                                    {
                                        Items: [
                                        Expr.Literal { Value: Atom failed }, Expr.Literal { Value: Atom absent }, Expr.Variable echo]
                                    }
                                }]
                            }
                        },
                        Expr.Match { Pattern: var discarded, Value: Expr.Case continuation },
                        Expr.Variable returned] items
                    }
                }])
            {
                return false;
            }

            var names = new HashSet<string>(StringComparer.Ordinal);
            if (!BindOnce(
                names,
                left,
                right,
                record,
                key,
                list,
                augmented,
                selector,
                initial,
                result
            )
                || !IsWildcard(unused) || !IsWildcard(discarded)
                || source.Name != record.Name || !HasProvenRecordInput(
                    function,
                    2,
                    input.Name,
                    input.Arity
                )
                || !MatchesVariables(identify.Arguments, left, right) || !TryResolveOrdinaryCallTarget(identify, out _)
                || !MatchesVariables(probe.Arguments, key, initial) || yes.Equals(no)
                || !HasLocalLiteralExits(probe, [yes, no])
                || !MatchesVariables(trigger.Arguments, key, augmented) || !TryResolveOrdinaryCallTarget(trigger, out _)
                || echo.Name != key.Name || returned.Name != result.Name)
            {
                return false;
            }

            var fields = new Dictionary<string, Expr.RecordAccess>(StringComparer.Ordinal) { [initial.Name] = input };
            for (int i = 6; i < items.Count - 3; i++)
            {
                if (items[i] is not Expr.Match { Pattern: Erlang.Pattern.Variable name, Value: Expr.RecordAccess field }
                    || !BindOnce(names, name) || !IsSameRecordSlot(field, input))
                {
                    return false;
                }
                fields.Add(name.Name, field);
            }

            if (ReadTimedProducts(
                receive,
                key.Name,
                failed,
                fields
            ) is not { } products
                || ReadConditionalArgument(
                    decision,
                    names,
                    key.Name,
                    false
                ) is not { } branch
                || ReadTimedContinuation(
                    continuation,
                    key.Name,
                    result.Name,
                    products.Success,
                    failed,
                    input,
                    names
                ) is not { } finish
                || ReadWrappedSplice(
                    combine,
                    optional,
                    key.Name,
                    list.Name,
                    input
                ) is not { } splice
                || ReadComparedCallSuffix(
                    read,
                    selector,
                    dispatch,
                    left,
                    right,
                    record
                ) is not { } route)
            {
                return false;
            }

            // The proof above accounts for both atom exits. Keep the
            // exhaustive selection untyped after local call annotation.
            owner.exhaustedAtomSelections.Add((owner.nextLabel - 1, probe.Function, probe.Arguments.Count));
            int missed = Label();
            int joined = Label();
            int bad = Label();
            EmitGeneralFrame(3, 3, 5);
            SaveOutgoingX(2, 2);
            SaveOutgoingX(1, 3);
            SaveOutgoingX(0, 4);
            var at = EmitBranchCall(identify, location);
            at = splice(at);
            at = route(at);
            EmitSavedRecordField(2, input.Index, 1);
            ReloadOutgoingY(1, 0);
            at = EmitBranchCall(probe, at);
            owner.EmitAtomTest(0, yes.Name, missed);
            EmitConditionalArgument(
                branch,
                at,
                1,
                bad
            );
            ReloadOutgoingY(0, 1);
            EmitFrameInitialization(0, 1);
            ReloadOutgoingY(1, 0);
            EmitBranchCall(trigger, CallLocation(branch.Test, at));
            EmitTimedProducts(
                products.Stages,
                products.Success,
                failed,
                joined,
                1,
                2,
                4
            );
            Mark(missed);
            EmitOwnedRecordHeap(4, 0);
            EmitEchoedProduct(failed, 1, absent);
            SaveOutgoingX(0, 4);
            finish(joined);
            EmitBooleanCaseFailure(bad, CaseSourceLocation(branch.Decision));

            return true;
        }
    }
}
