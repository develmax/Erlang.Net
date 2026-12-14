using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitTerminatedBinaryFold(FunctionDefinition function, int failure)
        {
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
