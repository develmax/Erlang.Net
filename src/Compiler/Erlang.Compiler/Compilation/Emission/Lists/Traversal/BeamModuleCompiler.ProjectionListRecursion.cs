using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProjectedListRecursion(FunctionDefinition function)
        {
            if (function.Clauses is not [
                { Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail }], Body: var body },
                { Guard: null, Patterns: [var nil], Body: var empty }
            ] || !IsEmptyListPattern(nil) || !IsNilExpression(empty) || !DistinctBindings(head, tail))
            {
                return false;
            }

            int info = owner.nextLabel - 2;
            if (body is Expr.Case
                {
                    Value: var producer,
                    Clauses: [
                    { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom marker }], Body: Expr.Call skip },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable bound], Body: Expr.Sequence
                        {
                            Items: [
                                Expr.Match { Pattern: Erlang.Pattern.Variable remainder, Value: Expr.Call map },
                                Expr.List { Items: [Expr.Variable item], Tail: Expr.Variable rest }
                            ]
                        }
                    }
                    ]
                } && DistinctBindings(
                    head,
                    tail,
                    bound,
                    remainder
                ) && bound.Name == item.Name && remainder.Name == rest.Name
                && Self(skip) && Self(map) && ReadProjectionChain(producer, head.Name) is { } chain)
            {
                int retain = Label();
                int done = Label();
                owner.EmitNonemptyList(0, done);
                EmitGeneralFrame(1, 1, 2);
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
                var previous = EmitProjectionChain(chain);
                // The produced head's first use dominates the fork. Put it in
                // its home before the test so the retain branch needs no spill.
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    0
                );
                owner.EmitAtomTest(0, marker.Name, retain);
                owner.MoveToX0(YRegisterTag, 1);
                EmitPreparedFrameTail(new(
                    skip,
                    null,
                    [],
                    []
                ), previous, 2);
                Mark(retain);
                owner.MoveToX0(YRegisterTag, 1);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
                EmitRangeTrim(1, 1);
                EmitEntryCall(new(
                    map,
                    null,
                    [],
                    []
                ), previous);
                ReturnSavedHead();
                Mark(done);
                owner.EmitNilTest(XRegisterTag, 0, info);
                owner.instructions.WriteByte(Return);

                return true;
            }

            if (body is not Expr.Sequence
                {
                    Items: [
                Expr.Match { Pattern: Erlang.Pattern.Variable first, Value: var one },
                Expr.Match { Pattern: Erlang.Pattern.Variable second, Value: var two },
                Expr.Match { Pattern: Erlang.Pattern.Variable list, Value: Expr.Call recurse },
                Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable result, Value: Expr.Call
                        {
                            Arguments: [
                    Expr.Variable source, Expr.Variable left, Expr.Variable right
                ]
                        } finish
                    },
                Expr.List { Items: [Expr.Variable current], Tail: Expr.Variable remaining }
            ]
                } || !DistinctBindings(
                    head,
                    tail,
                    first,
                    second,
                    list,
                    result
                ) || !Self(recurse)
                || current.Name != result.Name || remaining.Name != list.Name || source.Name != head.Name
                || left.Name != first.Name || right.Name != second.Name || ReadProjectionChain(one, head.Name) is not { } a
                || ReadProjectionChain(two, head.Name) is not { } b || !TryResolveOrdinaryCallTarget(finish, out var module))
            {
                return false;
            }

            int end = Label();
            owner.EmitNonemptyList(0, end);
            EmitGeneralFrame(1, 2, 3);
            owner.EmitListParts(
                0,
                YRegisterTag,
                2,
                YRegisterTag,
                1
            );
            owner.MoveToX0(YRegisterTag, 2);
            var site = EmitProjectionChain(a);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            owner.MoveToX0(YRegisterTag, 2);
            site = EmitProjectionChain(b, site);
            owner.Op(Swap, YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            EmitEntryCall(new(
                recurse,
                null,
                [],
                []
            ), site);
            // X3 preserves the input before X0 takes over its frame slot.
            // Kill Y0 and Y1 before restoring X0, as in beam_trim.
            owner.MoveRegister(
                YRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.MoveRegister(
                YRegisterTag,
                2,
                XRegisterTag,
                3
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                2
            );
            owner.MoveRegister(
                YRegisterTag,
                1,
                XRegisterTag,
                2
            );
            EmitRangeTrim(2, 1);
            owner.MoveToX0(XRegisterTag, 3);
            EmitEntryCall(new(
                finish,
                module,
                [],
                []
            ), CallLocation(recurse, site));
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            owner.Op(PutList, XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(1);
            Mark(end);
            owner.EmitNilTest(XRegisterTag, 0, info);
            owner.instructions.WriteByte(Return);

            return true;

            bool Self(Expr.Call call) => call is
            { Module: null, DynamicRemote: false, Arguments: [Expr.Variable input] }
                && call.Function == function.Name && input.Name == tail.Name;
        }
    }
}
