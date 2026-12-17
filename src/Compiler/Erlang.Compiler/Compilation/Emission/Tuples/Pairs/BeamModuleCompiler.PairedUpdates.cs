using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record LookupPair(
            Erlang.Pattern.Variable Key,
            Erlang.Pattern.Variable Value,
            Term Selector,
            Expr.Call Read
        );

        private LookupPair? ReadLookupPair(Expr statement, Erlang.Pattern.Variable data, Erlang.Pattern.Variable argument)
        {
            if (statement is not Expr.Match
                {
                    Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable value] },
                    Value: Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [
                        Expr.Literal selector, Expr.Variable source, Expr.Variable input]
                    } read
                }
                || data.Name != source.Name || input.Name != argument.Name || !TryResolveOrdinaryCallTarget(read, out _)
                || !localFunctions.TryGetValue((read.Function, 3), out var factory) || owner.IsDeclaredNative((read.Function, 3))
                || factory.Clauses.Any(row => row.Body is not (Expr.Tuple or Expr.Sequence { Items: [.., Expr.Tuple] }))
                || !ReturnsTuple(
                    read,
                    2,
                    [],
                    exact: true
                ))
            {
                return null;
            }

            return new(
                key,
                value,
                selector.Value,
                read
            );
        }

        private sealed record CheckedOpen(
            Expr.Call Make,
            Erlang.Pattern.Variable Name,
            Term Prefix,
            Expr.Case Choice,
            Expr.Call Open,
            Term Head,
            Term Field,
            Term Tail,
            Atom Valid,
            Erlang.Pattern.Variable Handle,
            Expr Next,
            Atom Failure,
            Erlang.Pattern.Variable Reason,
            Atom Error,
            Term Object
        );

        private CheckedOpen? ReadCheckedOpen(
            Expr prepare,
            Expr operation,
            LookupPair pair,
            Erlang.Pattern.Variable[] parameters
        )
        {
            if (prepare is not Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable name,
                    Value: Expr.Call { Arguments: [var start, ..] } build
                }
                || !MatchesVariables(build.Arguments.Skip(1).ToArray(), parameters)
                || operation is not Expr.Case
                {
                    Value: Expr.Call
                    {
                        Arguments: [Expr.Variable input, Expr.List
                        {
                            Tail: null,
                            Items: [var head, Expr.Tuple { Items: [Expr.Literal label, Expr.Variable value] }, ..]
                        } options]
                    } open,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom ok }, Erlang.Pattern.Variable handle] }],
                        Body: var next
                    },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom fail }, Erlang.Pattern.Variable reason] }],
                        Body: Expr.Tuple
                        {
                            Items: [Expr.Literal { Value: Atom error }, Expr.Tuple
                            {
                                Items: [
                                Expr.Tuple { Items: [Expr.Literal what, Expr.Variable key] }, Expr.Variable payload]
                            }]
                        }
                    }]
                } choice
                || input.Name != name.Name || value.Name != pair.Value.Name || key.Name != pair.Key.Name
                || reason.Name != payload.Name || ok.Equals(fail) || !TryResolveOrdinaryCallTarget(build, out _)
                || !TryResolveOrdinaryCallTarget(open, out _) || !AttributeLiteral.TryNormalizeConstant(start, out var prefix)
                || !AttributeLiteral.TryNormalizeConstant(head, out var first)
                || !AttributeLiteral.TryNormalizeConstant(new Expr.List(options.Items.Skip(2).ToArray(), null), out var tail))
            {
                return null;
            }

            return new(
                build,
                name,
                prefix,
                choice,
                open,
                first,
                label.Value,
                tail,
                ok,
                handle,
                next,
                fail,
                reason,
                error,
                what.Value
            );
        }

        private sealed record ReplacedValue(
            Expr.Call Write,
            Term Key,
            Term Position,
            Term Tag,
            Erlang.Pattern.Variable Output
        );

        private ReplacedValue? ReadReplacedValue(Expr statement, Erlang.Pattern.Variable source, Erlang.Pattern.Variable handle)
        {
            if (statement is not Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable output,
                    Value: Expr.Call
                    {
                        Arguments: [Expr.Literal key, Expr.Literal index, Expr.Variable input,
                        Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable payload] }]
                    } update
                }
                || input.Name != source.Name || handle.Name != payload.Name || !TryResolveOrdinaryCallTarget(update, out _))
            {
                return null;
            }

            return new(
                update,
                key.Value,
                index.Value,
                tag.Value,
                output
            );
        }

        private bool TryEmitPairedResourceUpdates(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable unused, Erlang.Pattern.Variable data, Erlang.Pattern.Variable arg],
                    Body: Expr.Sequence
                    {
                        Items: [var path1, var path2,
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable a, Value: Expr.Call
                            { Arguments: [Expr.Literal keyA, Expr.Variable inputA] } fetchA
                        },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable b, Value: Expr.Call
                            { Arguments: [Expr.Literal keyB, Expr.Variable inputB] } fetchB
                        },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable c, Value: Expr.Call
                            { Arguments: [Expr.Literal keyC, Expr.Variable inputC, Expr.Literal initial] } fetchC
                        },
                        var name1, var op1]
                    }
                }]
                || ReadLookupPair(path1, data, arg) is not { } left || ReadLookupPair(path2, data, arg) is not { } right
                || inputA.Name != data.Name || inputB.Name != data.Name || inputC.Name != data.Name
                || new[] { fetchA, fetchB, fetchC }.Any(call => !TryResolveOrdinaryCallTarget(call, out _))
                || ReadCheckedOpen(
                    name1,
                    op1,
                    left,
                    [a, b, c]
                ) is not { Next: Expr.Sequence { Items: [var name2, var op2] } } first
                || ReadCheckedOpen(
                    name2,
                    op2,
                    right,
                    [a, b, c]
                ) is not
                {
                    Next: Expr.Sequence
                    {
                        Items: [
                    var one, var two, Expr.Tuple { Items: [Expr.Literal { Value: Atom returned }, Expr.Variable output] }]
                    }
                } second
                || ReadReplacedValue(one, data, first.Handle) is not { } update
                || ReadReplacedValue(two, update.Output, second.Handle) is not { } finish || output.Name != finish.Output.Name)
            {
                return false;
            }

            Erlang.Pattern.Variable[] bound = [data, arg, left.Key, left.Value, right.Key, right.Value, a, b, c, first.Name,
                first.Handle, second.Name, second.Handle, update.Output, finish.Output];
            if (!DistinctBindings(bound) || !IndependentVariables([unused], bound)
                || !DistinctBindings([.. bound, first.Reason]) || !DistinctBindings([.. bound, second.Reason])
                || unused.Name == first.Reason.Name || unused.Name == second.Reason.Name)
            {
                return false;
            }

            int openSecond = Label();
            int commit = Label();
            int laterError = Label();
            int earlyError = Label();
            int laterMiss = Label();
            int earlyMiss = Label();
            EmitFrameAllocation(3, 8);
            EmitFrameInitialization(0, 6);
            SaveOutgoingX(2, 6);
            SaveOutgoingX(1, 7);
            owner.EmitConstant(left.Selector, 0);
            var at = EmitBranchCall(left.Read, location);
            SaveRequestField(0, 0, 5);
            ReloadOutgoingY(6, 2);
            ReloadOutgoingY(7, 1);
            SaveOutgoingX(0, 6);
            owner.EmitConstant(right.Selector, 0);
            at = EmitBranchCall(right.Read, at);
            SaveRequestField(0, 0, 4);
            SaveOutgoingX(0, 3);
            ReloadOutgoingY(7, 1);
            owner.EmitConstant(keyA.Value, 0);
            at = EmitBranchCall(fetchA, at);
            SaveOutgoingX(0, 2);
            ReloadOutgoingY(7, 1);
            owner.EmitConstant(keyB.Value, 0);
            at = EmitBranchCall(fetchB, at);
            SaveOutgoingX(0, 1);
            ReloadOutgoingY(7, 1);
            owner.EmitConstant(initial.Value, 2);
            owner.EmitConstant(keyC.Value, 0);
            at = EmitBranchCall(fetchC, at);
            ReloadOutgoingY(2, 1);
            SaveOutgoingX(0, 0);
            ReloadOutgoingY(1, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                3
            );
            Open(
                first,
                6,
                6,
                openSecond,
                earlyError,
                earlyMiss
            );
            ReloadOutgoingY(0, 3);
            ReloadOutgoingY(1, 2);
            ReloadOutgoingY(2, 1);
            owner.EmitSlotKills([0, 1, 2, 5]);
            Open(
                second,
                3,
                5,
                commit,
                laterError,
                laterMiss
            );
            Replace(update, true);
            Replace(finish, false);
            EmitTaggedRegisterResult(returned);
            owner.EmitFrameReturn();
            Failure(second, laterError, 5);
            Failure(first, earlyError, 6);
            Mark(laterMiss);
            EmitCaseEnd(CaseSourceLocation(second.Choice));
            Mark(earlyMiss);
            EmitCaseEnd(CaseSourceLocation(first.Choice));

            return true;

            void Open(
                CheckedOpen step,
                int source,
                int target,
                int success,
                int failed,
                int miss
            )
            {
                owner.EmitConstant(step.Prefix, 0);
                at = EmitBranchCall(step.Make, at);
                EmitOwnedRecordHeap(3 + 2 * ConsHeapWords, 1);
                owner.EmitTuplePart(
                    source,
                    1,
                    1,
                    YRegisterTag
                );
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.LiteralOperand(step.Field);
                owner.Operand(XRegisterTag, 1);
                owner.Op(PutList, XRegisterTag, 1);
                owner.LiteralOperand(step.Tail);
                owner.Operand(XRegisterTag, 1);
                EmitBranchCons(() => owner.LiteralOperand(step.Head), 1, 1);
                owner.EmitSlotKills([source]);
                at = EmitBranchCall(step.Open, at);
                EmitTupleArityGuard(0, 2, miss);
                EmitRegisterCaseTagSelection([(step.Failure, failed), (step.Valid, success)], miss, savedPayload: target);
                Mark(success);
            }

            void Replace(ReplacedValue step, bool retain)
            {
                EmitOwnedRecordHeap(3, retain ? 0 : 1);
                owner.EmitTupleHeader(XRegisterTag, 2, 3);
                owner.LiteralOperand(step.Tag);
                owner.Operand(YRegisterTag, retain ? 6 : 0);
                owner.EmitConstant(step.Position, 1);
                if (retain)
                {
                    ReloadOutgoingY(7, 2);
                    owner.MoveRegister(
                        YRegisterTag,
                        5,
                        YRegisterTag,
                        7
                    );
                }
                else
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        2
                    );
                }
                EmitRangeTrim(retain ? 7 : 1, retain ? 1 : 0);
                owner.EmitConstant(step.Key, 0);
                at = EmitBranchCall(step.Write, at);
            }

            void Failure(CheckedOpen step, int label, int slot)
            {
                Mark(label);
                EmitOwnedRecordHeap(9, 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(step.Object);
                owner.Operand(YRegisterTag, slot - 1);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(YRegisterTag, slot);
                EmitLookupTag(step.Error, 0);
                owner.EmitFrameReturn(8);
            }
        }
    }
}
