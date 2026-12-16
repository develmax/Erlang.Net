using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record FormattedExit(
            Expr.Call Print,
            Term Format,
            Expr.Call Finish,
            Term Value,
            int Entry
        );

        private FormattedExit? ReadFormattedExit(Expr body, params Erlang.Pattern.Variable[] arguments)
        {
            if (body is not Expr.Sequence
                {
                    Items: [
                    Expr.Call { Arguments: [var format, Expr.List { Tail: null } values] } print,
                    Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Literal literal] } end]
                }
                || !MatchesVariables(values.Items, arguments) || !AttributeLiteral.TryNormalizeConstant(format, out var message)
                || !TryResolveOrdinaryCallTarget(print, out _) || !entries.TryGetValue((end.Function, 1), out int entry))
            {
                return null;
            }

            return new(
                print,
                message,
                end,
                literal.Value,
                entry
            );
        }

        private void EmitFormattedExit(FormattedExit plan, BeamSourceLocation previous)
        {
            owner.EmitConstant(plan.Format, 0);
            EmitBranchCall(plan.Print, previous);
            owner.EmitConstant(plan.Value, 0);
            EmitTailLocal(owner.LocalCallTarget(plan.Finish.Function, 1, plan.Entry), 1, 0);
        }

        private sealed record HeaderConsumer(Atom Tag, Expr.Call Read, FormattedExit Miss);

        private HeaderConsumer? ReadHeaderConsumer(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Variable ignored,
                    Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable header] }]
                        }], Tail: Erlang.Pattern.Variable tail
                    }],
                    Body: Expr.Tuple { Items: [Expr.Variable saved, Expr.Call consume] }
                },
                { Guard: null, Patterns: [Erlang.Pattern.Variable], Body: var fallback }]
                || !DistinctBindings(header, tail) || !IndependentVariables([ignored], header, tail) || header.Name != saved.Name
                || !MatchesVariables(consume.Arguments, header, tail) || !TryResolveOrdinaryCallTarget(consume, out _)
                || ReadFormattedExit(fallback) is not { } failure
                || !HasOnlyLocalCalls(function, 1, (caller, call) =>
                    ReadStreamConversion(caller) is { } proof && ReferenceEquals(proof.Convert, call)))
            {
                return null;
            }

            return new(tag, consume, failure);
        }

        private bool TryEmitAnnotatedRows(FunctionDefinition function)
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure || !CanUseEntryTypeFacts())
            {
                return false;
            }

            if (function.Arity == 1 && ReadHeaderConsumer(function) is { } plan)
            {
                int absent = Label();
                owner.EmitNonemptyList(0, absent);
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    0
                );
                owner.EmitTuplePart(1, 1, 1);
                owner.EmitCatchTagTest(1, plan.Tag.Name, absent);
                EmitFrameAllocation(2, 1);
                SaveRequestField(1, 1, 0);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(0, 0);
                EmitBranchCall(plan.Read, location);
                EmitOwnedRecordHeap(3, 1);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(YRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(1);
                Mark(absent);
                EmitFrameAllocation(0, 0);
                owner.EmitConstant(Nil.Value, 1);
                EmitFormattedExit(plan.Miss, location);

                return true;
            }

            if (function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable context, Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple
                        { Items: [Erlang.Pattern.Variable annotation, Erlang.Pattern.Variable data] }], Tail: Erlang.Pattern.Variable tail
                    }],
                    Guard: var check, Body: Expr.Case
                    {
                        Value: Expr.Call
                        {
                            Arguments: [
                        Expr.Call
                            {
                                Function: AutoImportNames.Element, Arguments: [Expr.Literal { Value: Integer index },
                            Expr.Variable source]
                            } field, Expr.Literal position, Expr.Variable key]
                        } lookup, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom success }, var any] }],
                            Body: Expr.List { Items: [Expr.Variable value], Tail: Expr.Call { Module: null, DynamicRemote: false } loop }
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: var missing }]
                    }
                },
                { Guard: null, Patterns: [Erlang.Pattern.Variable, var empty], Body: var nil },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable arg, Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Variable head],
                        Tail: Erlang.Pattern.Variable rest
                    }], Body: var invalid
                }]
                || !DistinctBindings(
                    context,
                    annotation,
                    data,
                    tail
                ) || !IndependentVariables(
                    [other],
                    context,
                    annotation,
                    data,
                    tail
                )
                || !IndependentVariables([arg, rest], head) || IsWildcard(head) || !IsWildcard(any)
                || !IsUnaryBif(check, AutoImportNames.IsTuple, data) || !owner.ResolvesErlangBif(field) || !TryResolveOrdinaryCallTarget(lookup, out _)
                || source.Name != data.Name || key.Name != context.Name || value.Name != data.Name || loop.Function != function.Name
                || !MatchesVariables(loop.Arguments, context, tail) || !IsEmptyListPattern(empty) || !IsNilExpression(nil)
                || ReadFormattedExit(missing, data, annotation) is not { } notFound || ReadFormattedExit(invalid, head) is not { } malformed
                || !HasOnlyLocalCalls(
                    function,
                    2,
                    (caller, call) => caller == function ? ReferenceEquals(call, loop)
                    : ReadHeaderConsumer(caller) is { } consumer && ReferenceEquals(consumer.Read, call)
                ))
            {
                return false;
            }

            int miss = Label();
            int bad = Label();
            int stop = Label();
            owner.EmitNonemptyList(1, stop);
            owner.EmitListParts(
                1,
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            owner.EmitTuplePart(2, 0, 3);
            owner.EmitTuplePart(2, 1, 4);
            owner.Op(IsTuple, LabelTag, bad);
            owner.Operand(XRegisterTag, 4);
            owner.EmitCallLine(field, location);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, field.Function, 2));
            owner.LiteralOperand(index);
            owner.EmitTypedRegister(4, TupleTypeBits);
            owner.Operand(XRegisterTag, 2);
            EmitFrameAllocation(5, 4);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(4, 1);
            SaveOutgoingX(1, 2);
            SaveOutgoingX(0, 3);
            owner.EmitConstant(position.Value, 1);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 2);
            var previous = EmitBranchCall(lookup, CallLocation(field, location));
            owner.EmitCatchTagTest(0, success.Name, miss);
            ReloadOutgoingY(2, 1);
            ReloadOutgoingY(3, 0);
            owner.MoveRegister(
                YRegisterTag,
                1,
                YRegisterTag,
                3
            );
            EmitRangeTrim(3, 1);
            EmitBranchCall(loop, previous);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
            owner.EmitFrameReturn(1);
            Mark(miss);
            EmitOwnedRecordHeap(2 * ConsHeapWords, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), null, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 1), 0, 1);
            EmitRangeTrim(4, 0);
            EmitFormattedExit(notFound, previous);
            Mark(bad);
            EmitFrameAllocation(3, 0, ConsHeapWords);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 2), null, 1);
            EmitFormattedExit(malformed, location);
            Mark(stop);
            owner.EmitConstant(Nil.Value, 0);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);

            return true;
        }
    }
}
