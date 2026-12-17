using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // The loop's last arguments are a monotone counter, a result accumulator
        // and a map accumulating exceptional outcomes. Verify the two back edges
        // and all seeds before removing a map or integer test.
        private sealed record CountedMapLoop(
            int Width,
            Atom Field,
            Expr.Case Dispatch,
            Expr.Try Protected,
            EntryCall[] Convert,
            Term[] Prefix,
            Expr.Binary Append,
            int Left,
            int Right,
            Expr.Call Combine,
            Expr.Call Request,
            EntryCall[] Transform,
            Atom Complete,
            Term Stop,
            Atom Success,
            Atom Exception,
            Atom Cause,
            Atom Context,
            Expr.Call Accept,
            Expr.Call Recover
        );

        private CountedMapLoop? ReadCountedMapLoop(FunctionDefinition function)
        {
            int width = function.Arity;
            if (!CanEmitClosedTryTuple(function) || width < 5 || width > BeamWire.MaximumArity - 3
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [.., Erlang.Pattern.Variable count, Erlang.Pattern.Variable acc, AliasPattern output],
                    Body: Expr.Sequence
                    {
                        Items: [
                                Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable context,
                            Value: Expr.Call
                            {
                                Arguments: [Expr.Variable right, Expr.Binary
                                {
                                    Operator: ErlangOperators.Append, Left: Expr.Variable left,
                                    Right: Expr.Binary { Operator: ErlangOperators.Append, Left: var prefix, Right: var conversion }
                                } append]
                            } combine
                        },
                                Expr.Case
                        {
                            Value: Expr.Call request, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [
                                                Erlang.Pattern.Literal { Value: Atom stop }, Erlang.Pattern.Literal done]
                                }],
                                Body: Expr.Tuple finished
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [
                                                Erlang.Pattern.Literal { Value: Atom ok }, Erlang.Pattern.Variable input]
                                }],
                                Body: Expr.Try
                                {
                                    Body: var transform, After: null,
                                    Clauses: [{ Patterns: [Erlang.Pattern.Variable value], Guard: { } test, Body: Expr.Call accept }],
                                    Catches: [
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                                        {
                                            Items: [
                                                    Erlang.Pattern.Literal { Value: Atom category }, Erlang.Pattern.Variable reason, var stack]
                                        }],
                                        Body: Expr.Call recover
                                    }]
                                } attempt
                            }]
                        } choice]
                    }
                } row]
                || !TryReadPatternAlias(output, out var state, out var pattern)
                || pattern is not MapPattern map || ReadAtomMapFields(map) is not [{ Key: var key, Variable: var history }]
                || row.Patterns.Take(width - 3).Any(p => p is not Erlang.Pattern.Variable)
                || !MatchesVariables(finished.Items, state, acc) || stop.Name == ok.Name
                || !MatchesVariables(request.Arguments, context) || !IsEffectWildcard(stack)
                || !IsDirectStateBif(test, AutoImportNames.IsBinary, value.Name)
                || AppendPrefix(prefix) is not { Count: > 0 } parts || ReadConstantArguments(parts) is not { } bytes
                || ReadProjectionChain(conversion, count.Name) is not { } convert
                || ReadProjectionChain(transform, input.Name) is not { } parse
                || !TryResolveOrdinaryCallTarget(combine, out var joinModule)
                || !TryResolveOrdinaryCallTarget(request, out var requestModule))
            {
                return null;
            }

            var args = row.Patterns.Take(width - 3).Cast<Erlang.Pattern.Variable>().ToArray();
            int source = Array.FindIndex(args, name => name.Name == left.Name);
            int other = Array.FindIndex(args, name => name.Name == right.Name);
            if (source < 0 || other < 0
                || !DistinctBindings([.. args, count, acc, state, history, context, input, value, reason])
                || !BackEdge(accept) || !BackEdge(recover)
                || accept.Arguments[^1] is not Expr.Variable original || original.Name != state.Name
                || !Prepend(accept.Arguments[^2], value, acc)
                || recover.Arguments[^2] is not Expr.Variable prior || prior.Name != acc.Name
                || recover.Arguments[^1] is not Expr.Map
                {
                    Base: Expr.Variable update, Fields: [
                        {
                            Exact: false, Key: Expr.Literal { Value: Atom changed },
                            Value: Expr.List
                            {
                                Items: [Expr.Tuple
                                {
                                    Items: [
                                Expr.Tuple { Items: [Expr.Literal { Value: Atom cause }, Expr.Variable exception] },
                                Expr.Tuple { Items: [Expr.Literal { Value: Atom origin }, Expr.Variable requestValue] }]
                                }],
                                Tail: Expr.Variable rest
                            }
                        }]
                }
                || update.Name != state.Name || changed.Name != key.Name || rest.Name != history.Name
                || exception.Name != reason.Name || requestValue.Name != context.Name)
            {
                return null;
            }

            bool seeded = false;
            if (!HasOnlyLocalCalls(function, width, (_, edge) => CheckSeed(edge)) || !seeded)
            {
                return null;
            }

            return new(
                width,
                key,
                choice,
                attempt,
                convert,
                bytes,
                append,
                source,
                other,
                combine with { Module = joinModule },
                request with { Module = requestModule },
                parse,
                stop,
                done.Value,
                ok,
                category,
                cause,
                origin,
                accept,
                recover
            );

            bool CheckSeed(Expr.Call edge)
            {
                if (ReferenceEquals(edge, accept) || ReferenceEquals(edge, recover))
                {
                    return true;
                }

                if (!TryFoldSourceConstant(edge.Arguments[^3], out var initial)
                    || initial is not Integer number || number.Value < 0
                    || !TryFoldSourceConstant(edge.Arguments[^1], out var seed)
                    || seed is not MapTerm fields
                    || !fields.Entries.Any(pair => pair.Key is Atom atom && atom.Name == key.Name && pair.Value is Nil))
                {
                    return false;
                }

                seeded = true;

                return true;
            }

            bool BackEdge(Expr.Call edge) =>
                HasOrdinaryClosedTryTarget(edge) && edge.Function == function.Name && edge.Arguments.Count == width
                && MatchesVariables(edge.Arguments.Take(args.Length).ToArray(), args)
                && edge.Arguments[^3] is Expr.Binary { Operator: ErlangOperators.Plus, Left: Expr.Variable operand } increment
                && operand.Name == count.Name && TryFoldSourceConstant(increment.Right, out var step)
                && step is Integer integer && integer.Value >= 0;

            static bool Prepend(Expr expression, Erlang.Pattern.Variable head, Erlang.Pattern.Variable tail)
            {
                return expression switch
                {
                    Expr.List { Items: [Expr.Variable h], Tail: Expr.Variable t } => h.Name == head.Name && t.Name == tail.Name,
                    Expr.Binary
                    {
                        Operator: ErlangOperators.Append,
                        Left: Expr.List { Items: [Expr.Variable h], Tail: null }, Right: Expr.Variable t
                    } => h.Name == head.Name && t.Name == tail.Name,
                    _ => false
                };
            }
        }

        private bool TryEmitCountedMapLoop(FunctionDefinition function)
        {
            if (ReadCountedMapLoop(function) is not { } loop)
            {
                return false;
            }

            int arity = loop.Width;
            int cursor = arity - 3;
            int handler = arity + 2;
            int frame = handler + 1;
            int failure = owner.nextLabel - 2;
            int success = Label();
            int recover = Label();
            int propagate = Label();
            int complete = Label();
            int invalid = Label();
            int unknown = Label();
            EmitKnownMapFields(
                XRegisterTag,
                arity - 1,
                failure,
                (loop.Field, XRegisterTag, arity)
            );
            EmitFrameAllocation(arity + 1, frame);
            EmitFrameInitialization(handler, frame, 0);
            for (int i = arity; i >= 0; i--)
            {
                SaveOutgoingX(i, Slot(i));
            }

            owner.MoveToX0(XRegisterTag, cursor);
            var at = EmitProjectionChain(loop.Convert);
            EmitOwnedRecordHeap(ConsHeapWords * loop.Prefix.Length, 1);
            for (int i = loop.Prefix.Length - 1; i >= 0; i--)
            {
                EmitBranchCons(() => owner.LiteralOperand(loop.Prefix[i]), 0, i == 0 ? 1 : 0);
            }

            ReloadOutgoingY(Slot(loop.Left), 0);
            owner.EmitArithmeticLine(loop.Append.SourceLine, ref at);
            EmitAppend();
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(Slot(loop.Right), 0);
            at = EmitBranchCall(loop.Combine, at);
            SaveOutgoingX(0, 0);
            at = EmitBranchCall(loop.Request, at);
            owner.EmitTupleCheck(0, 2, unknown);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            var branches = new[] { (loop.Complete, complete), (loop.Success, success) };
            EmitAtomMatrixSelection(1, unknown, branches.OrderBy(item => item.Item1, AtomDispatchOrder));

            Mark(success);
            owner.Op(TryEnter, YRegisterTag, handler);
            owner.Operand(LabelTag, recover);
            owner.MoveToX0(XRegisterTag, 2);
            var transformed = EmitProjectionChain(loop.Transform, at);
            owner.Op(TryEnd, YRegisterTag, handler);
            owner.Op(IsBinary, LabelTag, invalid);
            owner.Operand(XRegisterTag, 0);
            Continue(loop.Accept, transformed, false);

            Mark(recover);
            owner.Op(TryCase, YRegisterTag, handler);
            owner.Op(ExactEqualTest, LabelTag, propagate);
            owner.EmitTypedRegister(0, AtomTypeBits);
            owner.LiteralOperand(loop.Exception);
            Continue(loop.Recover, at, true);
            Mark(propagate);
            owner.Op(Raise, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);

            Mark(complete);
            owner.Op(ExactEqualTest, LabelTag, unknown);
            owner.Operand(XRegisterTag, 2);
            owner.LiteralOperand(loop.Stop);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(YRegisterTag, Slot(arity - 1));
            owner.Operand(YRegisterTag, Slot(arity - 2));
            owner.EmitFrameReturn(frame);

            Mark(invalid);
            if (loop.Protected.SourceLine != 0)
            {
                owner.EmitLine(new(loop.Protected.PreprocessorFile ?? location.File, loop.Protected.SourceLine));
            }

            owner.Op(TryCaseEnd, XRegisterTag, 0);
            Mark(unknown);
            EmitCaseEnd(CaseSourceLocation(loop.Dispatch));

            return true;

            int Slot(int register) => arity + 1 - register;

            void Continue(Expr.Call edge, BeamSourceLocation previous, bool caught)
            {
                var step = (Expr.Binary)edge.Arguments[cursor];
                TryFoldSourceConstant(step.Right, out var delta);
                int next = caught ? 0 : 1;
                owner.EmitArithmeticLine(step.SourceLine, ref previous);
                EmitCheckedArithmetic(step.Operator, caught ? 2 : 1);
                owner.EmitTypedRegister(
                    Slot(cursor),
                    IntegerTypeBits,
                    lower: 0,
                    registerTag: YRegisterTag
                );
                owner.LiteralOperand(delta);
                owner.Operand(XRegisterTag, next);
                if (caught)
                {
                    // The caught reason survives in X1, the increment in X0.
                    EmitOwnedRecordHeap(3 * 3 + ConsHeapWords, 2);
                    owner.EmitTupleHeader(XRegisterTag, 2, 1);
                    owner.LiteralOperand(loop.Cause);
                    owner.Operand(XRegisterTag, 1);
                    owner.EmitTupleHeader(XRegisterTag, 2, 2);
                    owner.LiteralOperand(loop.Context);
                    owner.Operand(YRegisterTag, 0);
                    owner.EmitTupleHeader(XRegisterTag, 2, 1);
                    owner.Operand(XRegisterTag, 1);
                    owner.Operand(XRegisterTag, 2);
                    owner.Op(PutList, XRegisterTag, 1);
                    owner.Operand(YRegisterTag, Slot(arity));
                    owner.Operand(XRegisterTag, 1);
                    EmitMapInstruction(
                        false,
                        0,
                        Slot(arity - 1),
                        2,
                        1,
                        arity - 1,
                        sourceTag: YRegisterTag
                    );
                    owner.LiteralOperand(loop.Field);
                    owner.Operand(XRegisterTag, 1);
                }
                else
                {
                    EmitOwnedRecordHeap(ConsHeapWords, 2);
                    owner.Op(PutList, XRegisterTag, 0);
                    owner.Operand(YRegisterTag, Slot(arity - 2));
                    owner.Operand(XRegisterTag, arity - 2);
                }

                for (int i = 2; i < cursor; i++)
                {
                    ReloadOutgoingY(Slot(i), i);
                }

                owner.MoveRegister(
                    XRegisterTag,
                    next,
                    XRegisterTag,
                    cursor
                );
                int unchanged = caught ? arity - 2 : arity - 1;
                ReloadOutgoingY(Slot(unchanged), unchanged);
                ReloadOutgoingY(Slot(1), 1);
                ReloadOutgoingY(Slot(0), 0);
                EmitPreparedFrameTail(new EntryCall(
                    edge,
                    null,
                    [],
                    []
                ), previous, frame);
            }
        }
    }
}
