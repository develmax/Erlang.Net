using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitBoundCallbackLoop(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity)))
                return false;

            return function.Arity switch
            {
                2 => TryEmitCallbackOwner(function),
                5 => TryEmitCallbackLoop(function),
                _ => false
            };
        }

        private sealed record CallbackLoop(
            Expr.Call Read,
            Term Initial,
            Atom Accepted,
            Expr.Call Apply,
            Atom Mapped,
            Expr.Call Replace,
            Atom Keep,
            Expr.Call Retain,
            Atom Rejected,
            Atom Failure,
            Atom End
        );

        private CallbackLoop? ReadCallbackLoop(FunctionDefinition function)
        {
            if (function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable source, Erlang.Pattern.Variable accumulated,
                        Erlang.Pattern.Variable callback, Erlang.Pattern.Variable position, Erlang.Pattern.Variable context],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable io, var init, Expr.Variable start] } read,
                        Clauses: [
                        {
                            Guard: null,
                            Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom accepted },
                                    Erlang.Pattern.Variable row, Erlang.Pattern.Variable end]
                            }],
                            Body: Expr.Case
                            {
                                Value: Expr.Catch
                                {
                                    Operand: Expr.Call
                                    {
                                        Function: AutoImportNames.Apply, DynamicRemote: false,
                                        Arguments: [Expr.Variable callable, Expr.List { Items: [Expr.Variable arg], Tail: null }]
                                    } invoke
                                },
                                Clauses: [
                                {
                                    Guard: null,
                                    Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [Erlang.Pattern.Literal { Value: Atom mapped },
                                                Erlang.Pattern.Variable value]
                                    }],
                                    Body: Expr.Call replace
                                },
                                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom keep }], Body: Expr.Call retain },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Variable reason],
                                    Body: Expr.Tuple
                                    {
                                        Items: [Expr.Literal { Value: Atom failure },
                                                Expr.Variable where, Expr.Variable why]
                                    }
                                }]
                            }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom rejected },
                                    Erlang.Pattern.Variable line, Erlang.Pattern.Variable error]
                            }],
                            Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom returned }, Expr.Variable same, Expr.Variable detail] }
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom stop }], Body: Expr.Variable result }]
                    }
                }]
                || !DistinctBindings(
                    source,
                    accumulated,
                    callback,
                    position,
                    context,
                    row,
                    end,
                    value
                )
                || !DistinctBindings(
                    source,
                    accumulated,
                    callback,
                    position,
                    context,
                    row,
                    end,
                    reason
                )
                || !DistinctBindings(
                    source,
                    accumulated,
                    callback,
                    position,
                    context,
                    line,
                    error
                )
                || accepted.Equals(rejected) || !rejected.Equals(returned) || same.Name != line.Name || detail.Name != error.Name
                || source.Name != io.Name || position.Name != start.Name || !TryFoldSourceConstant(init, out var initial)
                || !TryResolveOrdinaryCallTarget(read, out _) || !owner.ResolvesErlangBif(invoke)
                || callable.Name != callback.Name || arg.Name != row.Name || result.Name != accumulated.Name
                || where.Name != end.Name || why.Name != reason.Name)
                return null;

            if (!Recurs(replace, value) || !Recurs(retain, row))
                return null;

            return new(
                read,
                initial,
                accepted,
                invoke,
                mapped,
                replace,
                keep,
                retain,
                rejected,
                failure,
                stop
            );

            bool Recurs(Expr.Call site, Erlang.Pattern.Variable item) =>
                site is
                {
                    Module: null, DynamicRemote: false, Arguments: [Expr.Variable a,
                    Expr.List { Items: [Expr.Variable h], Tail: Expr.Variable t }, Expr.Variable c, Expr.Variable d, Expr.Variable e]
                }
                && site.Function == function.Name && a.Name == source.Name && h.Name == item.Name && t.Name == accumulated.Name
                && c.Name == callback.Name && d.Name == end.Name && e.Name == context.Name;
        }

        private bool TryEmitCallbackLoop(FunctionDefinition function)
        {
            if (ReadCallbackLoop(function) is not { } flow)
                return false;

            int accept = Label();
            int handler = Label();
            int scalar = Label();
            int bad = Label();
            int reject = Label();
            int end = Label();
            int unknown = Label();
            const int slots = 7;
            EmitFrameAllocation(5, slots);
            owner.instructions.WriteByte(InitYRegisters);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 3);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(YRegisterTag, slots - 1);
            SaveOutgoingX(4, 2);
            SaveOutgoingX(2, 3);
            SaveOutgoingX(1, 4);
            SaveOutgoingX(0, 5);
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                2
            );
            owner.EmitConstant(flow.Initial, 1);
            var at = EmitBranchCall(flow.Read, location);
            EmitProjectionTest(IsTuple, 0, end);
            owner.Op(TestArity, LabelTag, unknown);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 3);
            owner.EmitTuplePart(0, 0, 1);
            SaveRequestField(0, 2, 1);
            EmitLiteralBranches(
                1,
                unknown,
                (flow.Accepted, accept),
                (flow.Rejected, reject)
            );

            Mark(accept);
            SaveRequestField(0, 1, 0);
            owner.Op(CatchEnter, YRegisterTag, slots - 1);
            owner.Operand(LabelTag, handler);
            ReloadOutgoingY(3, 1);
            ReloadOutgoingY(0, 0);
            owner.EmitCallLine(flow.Apply, at);
            owner.Op(CallFun, BeamWire.UnsignedTag, 1);
            Mark(handler);
            owner.Op(CatchEnd, YRegisterTag, slots - 1);
            EmitProjectionTest(IsTuple, 0, scalar);
            EmitDetailRecordTest(
                0,
                2,
                flow.Mapped,
                bad,
                TupleTypeBits
            );
            Continue(flow.Replace, true);
            Mark(scalar);
            owner.EmitAtomTest(0, flow.Keep.Name, bad);
            Continue(flow.Retain, false);
            Mark(bad);
            EmitOwnedRecordHeap(4, 1);
            owner.EmitTagMatchTuple(
                0,
                (AtomTag, owner.Intern(flow.Failure.Name)),
                (YRegisterTag, 1),
                (XRegisterTag, 0)
            );
            owner.EmitFrameReturn(slots);
            Mark(reject);
            owner.EmitFrameReturn(slots);
            Mark(end);
            owner.EmitAtomTest(0, flow.End.Name, unknown);
            ReloadOutgoingY(4, 0);
            owner.EmitFrameReturn(slots);
            Mark(unknown);
            owner.EmitLine(at);
            owner.Op(CaseEnd, XRegisterTag, 0);

            return true;

            void Continue(Expr.Call site, bool mapped)
            {
                EmitOwnedRecordHeap(ConsHeapWords, mapped ? 1 : 0);
                if (mapped)
                    owner.EmitTuplePart(0, 1, 0);

                EmitFormatCons(
                    mapped ? XRegisterTag : YRegisterTag,
                    0,
                    YRegisterTag,
                    4,
                    1
                );
                ReloadOutgoingY(1, 3);
                ReloadOutgoingY(2, 4);
                ReloadOutgoingY(3, 2);
                ReloadOutgoingY(5, 0);
                EmitProtectedProjectionTail(site, slots, at);
            }
        }

        private bool TryEmitCallbackOwner(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable path, Erlang.Pattern.Variable callback],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable source, var mode] } open,
                        Clauses: [
                        {
                            Guard: null,
                            Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom tag },
                                Erlang.Pattern.Variable handle]
                            }],
                            Body: Expr.Case
                            {
                                Value: Expr.Call
                                {
                                    Module: null, DynamicRemote: false,
                                    Arguments: [Expr.Variable io, var initial, Expr.Variable test, var pos, Expr.Variable file]
                                } scan,
                                Clauses: [
                                {
                                    // ReuseTerminalEffectfulCaseCarriers has already
                                    // bound the original triple before the close call.
                                    Guard: null, Patterns: [AliasPattern
                                    {
                                        Left: Erlang.Pattern.Variable saved,
                                        Right: Erlang.Pattern.Tuple
                                        {
                                            Items: [
                                                Erlang.Pattern.Literal { Value: Atom key },
                                                Erlang.Pattern.Variable a, Erlang.Pattern.Variable b]
                                        }
                                    }],
                                    Body: Expr.Sequence { Items: [Expr.Call first, Expr.Variable returned] }
                                },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Variable result],
                                    Body: Expr.Sequence
                                    {
                                        Items: [Expr.Call second, Expr.Tuple
                                        { Items: [Expr.Literal { Value: Atom wrap }, Expr.Variable output] }]
                                    }
                                }]
                            }
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable ignored], Body: var fallback }]
                    }
                }]
                || !DistinctBindings(
                    path,
                    callback,
                    handle,
                    saved,
                    a,
                    b
                ) || !DistinctBindings(
                    path,
                    callback,
                    handle,
                    result
                )
                || !IndependentVariables([ignored], path, callback) || source.Name != path.Name
                || !TryFoldSourceConstant(mode, out var options) || !TryResolveOrdinaryCallTarget(open, out _)
                || handle.Name != io.Name || test.Name != callback.Name || file.Name != path.Name
                || !TryFoldSourceConstant(initial, out var seed) || seed is not Nil || !TryFoldSourceConstant(pos, out var start)
                || !MatchesVariables(first.Arguments, handle) || !MatchesVariables(second.Arguments, handle)
                || !TryResolveOrdinaryCallTarget(first, out _) || !TryResolveOrdinaryCallTarget(second, out _)
                || !TryFoldSourceConstant(fallback, out var error) || saved.Name != returned.Name
                || result.Name != output.Name || !localFunctions.TryGetValue((scan.Function, 5), out var loop)
                || ReadCallbackLoop(loop) is not { } flow || !flow.Failure.Equals(key) || !flow.Rejected.Equals(key))
                return false;

            // A cons is added on each back edge. From a nil seed, every
            // normal return here is either a proper list or a tagged triple.
            int list = Label();
            int failed = Label();
            EmitFrameAllocation(2, 3);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(0, 2);
            owner.EmitConstant(options, 1);
            var at = EmitBranchCall(open, location);
            EmitDetailRecordTest(
                0,
                2,
                tag,
                failed
            );
            SaveRequestField(0, 1, 0);
            ReloadOutgoingY(1, 2);
            owner.EmitConstant(start, 3);
            owner.EmitConstant(seed, 1);
            ReloadOutgoingY(2, 4);
            EmitFrameInitialization(1, 3);
            ReloadOutgoingY(0, 0);
            at = EmitBranchCall(scan, at);
            SaveOutgoingX(0, 2);
            owner.Op(IsTuple, LabelTag, list);
            owner.EmitTypedRegister(0, ProperListTypeBits | TupleTypeBits);
            Finish(first, false);
            Mark(list);
            Finish(second, true);
            Mark(failed);
            owner.EmitConstant(error, 0);
            owner.EmitFrameReturn(3);

            return true;

            void Finish(Expr.Call close, bool wrapped)
            {
                ReloadOutgoingY(0, 0);
                EmitRangeTrim(2, 1);
                EmitBranchCall(close, at);
                if (wrapped)
                {
                    EmitOwnedRecordHeap(3, 0);
                    owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(wrap.Name)), (YRegisterTag, 0));
                }
                else
                    ReloadOutgoingY(0, 0);

                owner.EmitFrameReturn(1);
            }
        }
    }
}
