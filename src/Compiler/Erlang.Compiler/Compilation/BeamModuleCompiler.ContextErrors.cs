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

        private bool TryEmitContextErrors(FunctionDefinition function)
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure)
            {
                return false;
            }

            return function.Arity switch
            {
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
