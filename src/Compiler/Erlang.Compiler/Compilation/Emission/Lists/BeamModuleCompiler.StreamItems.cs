using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ParsedItem(
            Expr.Call Request,
            Term[] Fields,
            Atom Success,
            Expr.Call Parse,
            Expr.Case Choice,
            Atom Parsed,
            Term Tag,
            Atom Invalid,
            Expr.Call Format,
            Atom Formatter,
            Expr.Call Report,
            Term Message,
            Atom Error,
            Atom End,
            Atom Stop,
            Expr.Call Unknown,
            Term Details,
            Atom Unhandled
        );

        private ParsedItem? ReadParsedItem(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable stream, Erlang.Pattern.Variable context, Erlang.Pattern.Variable position],
                    Guard: null, Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable raw, Value: Expr.Call
                            {
                                Arguments: [Expr.Variable handle,
                            Expr.Tuple { Items: [.., Expr.List { Items: [Expr.Variable offset], Tail: null }] } payload]
                            } request
                        },
                        Expr.Case
                        {
                            Value: Expr.Variable input, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom success },
                                Erlang.Pattern.Variable tokens, Erlang.Pattern.Variable next]
                                }], Body: Expr.Case
                                {
                                    Value: Expr.Call parse, Clauses: [
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                                        {
                                            Items: [Erlang.Pattern.Literal { Value: Atom ok },
                                        Erlang.Pattern.Variable item]
                                        }], Body: Expr.Tuple
                                        {
                                            Items: [
                                            Expr.Literal tag, Expr.Tuple pair, Expr.Variable following]
                                        }
                                    },
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                                        {
                                            Items: [Erlang.Pattern.Literal { Value: Atom error },
                                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable where, Erlang.Pattern.Variable module, Erlang.Pattern.Variable what] }]
                                        }],
                                        Body: Expr.Sequence
                                        {
                                            Items: [
                                            Expr.Match
                                            {
                                                Pattern: Erlang.Pattern.Variable text, Value: Expr.Call
                                                {
                                                    Arguments: [
                                                Expr.Variable m, Expr.Literal { Value: Atom formatter }, Expr.List
                                                    { Items: [Expr.Variable argument], Tail: null }]
                                                } format
                                            },
                                            Expr.Call { Arguments: [var message, Expr.List { Tail: null } details] } report,
                                            Expr.Literal { Value: Atom fail }]
                                        }
                                    }]
                                } choice
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom end }, Erlang.Pattern.Variable unused] }],
                                Body: Expr.Literal { Value: Atom stop }
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Variable unexpected], Body: Expr.Sequence
                                {
                                    Items: [
                                Expr.Call { Arguments: [var description, Expr.List { Tail: null } single] } unknown,
                                Expr.Literal { Value: Atom unhandled }]
                                }
                            }]
                        }]
                    }
                }]
                || !DistinctBindings(
                    stream,
                    context,
                    position,
                    raw,
                    tokens,
                    next,
                    item
                )
                || !DistinctBindings(
                    stream,
                    context,
                    position,
                    raw,
                    tokens,
                    next,
                    where,
                    module,
                    what,
                    text
                )
                || !DistinctBindings(
                    stream,
                    context,
                    position,
                    raw,
                    unexpected
                ) || !IndependentVariables(
                    [unused],
                    stream,
                    context,
                    position,
                    raw
                )
                || handle.Name != stream.Name || offset.Name != position.Name || raw.Name != input.Name || following.Name != next.Name
                || !MatchesVariables(parse.Arguments, tokens) || !MatchesVariables(pair.Items, position, item) || ok.Equals(error)
                || !IsExpandedApply(format) || m.Name != module.Name || what.Name != argument.Name
                || !MatchesVariables(
                    details.Items,
                    where,
                    context,
                    text
                ) || !MatchesVariables(single.Items, unexpected)
                || !AttributeLiteral.TryNormalizeConstant(message, out var template) || !AttributeLiteral.TryNormalizeConstant(description, out var info)
                || !TryResolveOrdinaryCallTarget(request, out _) || !TryResolveOrdinaryCallTarget(parse, out _)
                || !TryResolveOrdinaryCallTarget(report, out _) || !TryResolveOrdinaryCallTarget(unknown, out _))
            {
                return null;
            }

            var fields = new Term[payload.Items.Count - 1];
            for (int i = 0; i < fields.Length; i++)
            {
                if (!AttributeLiteral.TryNormalizeConstant(payload.Items[i], out var constant))
                {
                    return null;
                }

                fields[i] = constant;
            }

            return new(
                request,
                fields,
                success,
                parse,
                choice,
                ok,
                tag.Value,
                error,
                format,
                formatter,
                report,
                template,
                fail,
                end,
                stop,
                unknown,
                info,
                unhandled
            );
        }

        private bool TryEmitStreamItems(FunctionDefinition function)
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure)
            {
                return false;
            }
            if (function.Arity == 4)
            {
                return TryEmitStreamAccumulation(function);
            }
            if (function.Arity == 1)
            {
                return TryEmitStreamConversion(function);
            }
            if (function.Arity != 3 || ReadParsedItem(function) is not { } plan)
            {
                return false;
            }

            int read = Label();
            int parsed = Label();
            int invalid = Label();
            int eof = Label();
            int other = Label();
            int bad = Label();
            EmitFrameAllocation(3, 3, ConsHeapWords + plan.Fields.Length + 2);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(1, 2);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 2), null, 1);
            owner.EmitTupleHeader(XRegisterTag, plan.Fields.Length + 1, 1);
            foreach (var field in plan.Fields)
            {
                owner.LiteralOperand(field);
            }

            owner.Operand(XRegisterTag, 1);
            var at = EmitBranchCall(plan.Request, location);
            owner.EmitTupleArityDispatch(other, [(2, eof), (3, read)]);
            Mark(read);
            owner.EmitTuplePart(0, 0, 1);
            SaveRequestField(0, 2, 0);
            owner.EmitAtomTest(1, plan.Success.Name, other);
            owner.EmitTuplePart(0, 1, 0);
            var previous = EmitBranchCall(plan.Parse, at);
            EmitTupleArityGuard(0, 2, bad);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            EmitAtomMatrixSelection(1, bad, new[] { (plan.Parsed, parsed), (plan.Invalid, invalid) }
                .OrderBy(row => row.Item1, Comparer<Atom>.Create(CompareAtoms)));
            Mark(parsed);
            EmitOwnedRecordHeap(3 + 4, 3);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(plan.Tag);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            owner.EmitFrameReturn(3);
            Mark(invalid);
            EmitTupleArityGuard(2, 3, bad);
            SaveRequestField(2, 0, 1);
            owner.EmitTuplePart(2, 1, 0);
            owner.EmitTuplePart(2, 2, 1);
            owner.EmitConstant(plan.Formatter, 2);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitRangeTrim(1, 2);
            owner.EmitCallLine(plan.Format, previous);
            owner.Op(DynamicApply, BeamWire.UnsignedTag, 1);
            EmitOwnedRecordHeap(3 * ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 1), 0, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 1);
            EmitRangeTrim(2, 0);
            owner.EmitConstant(plan.Message, 0);
            EmitBranchCall(plan.Report, CallLocation(plan.Format, previous));
            owner.EmitConstant(plan.Error, 0);
            owner.EmitFrameReturn();
            Mark(eof);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitAtomTest(1, plan.End.Name, other);
            owner.EmitConstant(plan.Stop, 0);
            owner.EmitFrameReturn(3);
            Mark(other);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 1);
            EmitRangeTrim(3, 0);
            owner.EmitConstant(plan.Details, 0);
            EmitBranchCall(plan.Unknown, at);
            owner.EmitConstant(plan.Unhandled, 0);
            owner.EmitFrameReturn();
            Mark(bad);
            EmitCaseEnd(CaseSourceLocation(plan.Choice));

            return true;
        }

        private sealed record StreamConsumer(
            Expr.Call Read,
            Expr.Call Loop,
            Atom Error,
            Term Fail,
            Expr.Call Convert,
            Atom Tag
        );

        private StreamConsumer? ReadStreamConsumer(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b,
                    Erlang.Pattern.Variable n, Erlang.Pattern.Variable acc], Guard: null, Body: Expr.Case
                    {
                        Value: Expr.Call
                        { Module: null, DynamicRemote: false } read, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom yes },
                                Erlang.Pattern.Variable item, Erlang.Pattern.Variable next]
                            }], Body: Expr.Call
                            {
                                Module: null, DynamicRemote: false,
                                Arguments: [Expr.Variable x, Expr.Variable y, Expr.Variable line,
                                        Expr.List { Items: [Expr.Variable value], Tail: Expr.Variable old }]
                            } loop
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom failure }], Body: var fail },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom end }], Body: Expr.Tuple
                            {
                                Items: [
                                Expr.Literal { Value: Atom tag }, Expr.Call convert]
                            }
                        }]
                    }
                }]
                || !DistinctBindings(
                    a,
                    b,
                    n,
                    acc,
                    item,
                    next
                ) || !MatchesVariables(
                    read.Arguments,
                    a,
                    b,
                    n
                )
                || loop.Function != function.Name || x.Name != a.Name || y.Name != b.Name || line.Name != next.Name
                || value.Name != item.Name || old.Name != acc.Name || !MatchesVariables(convert.Arguments, acc)
                || !TryResolveOrdinaryCallTarget(convert, out _) || !AttributeLiteral.TryNormalizeConstant(fail, out var reason)
                || !localFunctions.TryGetValue((read.Function, 3), out var source) || owner.IsDeclaredNative((read.Function, 3))
                || ReadParsedItem(source) is not { } plan || !yes.Equals(plan.Tag) || failure.Equals(end)
                || new[] { plan.Error, plan.Unhandled, plan.Stop }.Any(atom => !atom.Equals(failure) && !atom.Equals(end)))
            {
                return null;
            }

            return new(
                read,
                loop,
                failure,
                reason,
                convert,
                tag
            );
        }

        private bool TryEmitStreamAccumulation(FunctionDefinition function)
        {
            if (ReadStreamConsumer(function) is not { } plan || !entries.TryGetValue((function.Name, 4), out int entry))
            {
                return false;
            }

            int other = Label();
            int finish = Label();
            EmitFrameAllocation(4, 3);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(0, 2);
            var at = EmitBranchCall(plan.Read, location);
            owner.Op(IsTuple, LabelTag, other);
            owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            owner.EmitTuplePart(0, 1, 1);
            EmitWithSavedTail(1, 0, 3);
            owner.EmitTuplePart(0, 2, 2);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(2, 0);
            EmitTailLocal(owner.LocalCallTarget(function.Name, 4, entry), 4, 3);
            Mark(other);
            owner.EmitAtomTest(0, plan.Error.Name, finish);
            owner.EmitConstant(plan.Fail, 0);
            owner.EmitFrameReturn(3);
            Mark(finish);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(3, 0);
            EmitBranchCall(plan.Convert, at);
            EmitTaggedRegisterResult(plan.Tag);
            owner.EmitFrameReturn();

            return true;
        }

        private sealed record StreamConversion(
            Expr.Call Open,
            Atom Tag,
            Expr.Call Convert,
            Atom Result,
            Atom Catch
        );

        private StreamConversion? ReadStreamConversion(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable source], Guard: null,
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Module: null, DynamicRemote: false } open, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable list] }],
                            Body: Expr.Try
                            {
                                Body: Expr.Call convert, After: null,
                                Clauses: [
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Variable item], Body: Expr.Tuple
                                        {
                                            Items: [
                                Expr.Literal { Value: Atom success }, Expr.Variable saved]
                                        }
                                    }],
                                Catches: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [
                                Erlang.Pattern.Literal { Value: Atom kind }, Erlang.Pattern.Variable reason, var stack]
                                    }], Body: Expr.Variable error
                                }]
                            }
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Variable same }]
                    }
                }]
                || !DistinctBindings(source, list, item) || !DistinctBindings(source, list, reason)
                || !DistinctBindings(source, other) || !IsWildcard(stack) || saved.Name != item.Name || reason.Name != error.Name
                || other.Name != same.Name || !MatchesVariables(open.Arguments, source) || !MatchesVariables(convert.Arguments, list)
                || !TryResolveOrdinaryCallTarget(convert, out _) || !localFunctions.TryGetValue((open.Function, 1), out var producer)
                || owner.IsDeclaredNative((open.Function, 1)) || ReadAcquiredUse(producer) is not
                {
                    Missing: TupleTerm { Items: [Atom failed, _] },
                    Initial: Nil, Read: { Module: null, DynamicRemote: false } read
                } || failed.Equals(tag)
                || !localFunctions.TryGetValue((read.Function, 4), out var consume) || owner.IsDeclaredNative((read.Function, 4))
                || ReadStreamConsumer(consume) is not
                {
                    Fail: TupleTerm { Items: [Atom invalid, _] },
                    Convert: { Module: ListModuleNames.Module, Function: ListModuleNames.Reverse, DynamicRemote: false }
                } plan
                || invalid.Equals(tag) || !plan.Tag.Equals(tag))
            {
                return null;
            }

            return new(
                open,
                tag,
                convert,
                success,
                kind
            );
        }

        private bool TryEmitStreamConversion(FunctionDefinition function)
        {
            if (ReadStreamConversion(function) is not { } plan)
            {
                return false;
            }

            int handler = Label();
            int raise = Label();
            int other = Label();
            EmitFrameAllocation(1, 1);
            EmitFrameInitialization(0, 1);
            var at = EmitBranchCall(plan.Open, location);
            owner.Op(IsTaggedTuple, LabelTag, other);
            owner.EmitTypedRegister(0, TupleTypeBits);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.LiteralOperand(plan.Tag);
            owner.EmitTuplePart(0, 1, 0);
            owner.Op(TryEnter, YRegisterTag, 0);
            owner.Operand(LabelTag, handler);
            EmitBranchCall(plan.Convert, at);
            owner.Op(TryEnd, YRegisterTag, 0);
            EmitTaggedRegisterResult(plan.Result);
            owner.EmitFrameReturn(1);
            Mark(handler);
            owner.Op(TryCase, YRegisterTag, 0);
            owner.Op(ExactEqualTest, LabelTag, raise);
            owner.EmitTypedRegister(0, AtomTypeBits);
            owner.LiteralOperand(plan.Catch);
            owner.MoveToX0(XRegisterTag, 1);
            owner.EmitFrameReturn(1);
            Mark(raise);
            owner.Op(Raise, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            Mark(other);
            owner.EmitFrameReturn(1);

            return true;
        }
    }
}
