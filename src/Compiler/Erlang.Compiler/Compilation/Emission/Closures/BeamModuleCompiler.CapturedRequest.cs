using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitCapturedRequestLoop(FunctionDefinition function)
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure || function.Arity < 3
                || function.Clauses is not [
                {
                    Guard: null, Body: Expr.Case
                    {
                        Value: Expr.Catch
                        {
                            Operand: Expr.Call
                            { Arguments: [Expr.Variable source, Expr.Variable handle, Expr.Literal limit] } attempt
                        }, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom success }, Erlang.Pattern.Variable result] }],
                            Body: Expr.Sequence { Items: [Expr.Call { Arguments: [.., Expr.Variable reply] } process, Expr.Call repeat] }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom failed }, Erlang.Pattern.Variable error] }],
                            Body: Expr.Sequence
                            {
                                Items: [Expr.Call { Arguments: [Expr.Variable why, Expr.Variable context, var locationArg] } report,
                            Expr.Call resume]
                            }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom caught }, Erlang.Pattern.Variable exception] }],
                            Body: Expr.Call
                            {
                                Module: null, DynamicRemote: false, Arguments: [Expr.Variable arg, Expr.List
                                {
                                    Tail: null,
                                    Items: [Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable value] }]
                                }, var details]
                            } leave
                        }]
                    } choice
                } row]
                || !IndependentVariables(row.Patterns, result) || !IndependentVariables(row.Patterns, error)
                || !IndependentVariables(row.Patterns, exception) || row.Patterns.Any(IsWildcard)
                || IsWildcard(result) || IsWildcard(error) || IsWildcard(exception) || reply.Name != result.Name || why.Name != error.Name
                || value.Name != exception.Name || caught.Equals(success) || caught.Equals(failed) || failed.Equals(success)
                || !TryResolveOrdinaryCallTarget(attempt, out _) || !TryResolveOrdinaryCallTarget(process, out _)
                || !TryResolveOrdinaryCallTarget(report, out _) || !TryResolveOrdinaryCallTarget(repeat, out _) || !TryResolveOrdinaryCallTarget(resume, out _)
                || !entries.TryGetValue((leave.Function, 3), out int exit) || !AttributeLiteral.TryNormalizeConstant(locationArg, out var trace)
                || !AttributeLiteral.TryNormalizeConstant(details, out var description))
            {
                return false;
            }

            int width = function.Arity;
            var inputs = row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            var slots = inputs.Select((p, i) => (p.Name, Index: i)).ToDictionary(x => x.Name, x => x.Index);
            if (!MatchesVariables(repeat.Arguments, inputs) || !MatchesVariables(resume.Arguments, inputs)
                || !slots.TryGetValue(source.Name, out int first) || first is 0 or 2 || !slots.TryGetValue(handle.Name, out int second)
                || second is 0 or 1 or 2 || !slots.TryGetValue(context.Name, out int config) || !slots.TryGetValue(arg.Name, out int saved)
                || process.Arguments.Count < 4)
            {
                return false;
            }

            var arguments = new List<(int Slot, int Register)>();
            for (int i = 0; i < process.Arguments.Count - 1; i++)
            {
                if (process.Arguments[i] is not Expr.Variable item || !slots.TryGetValue(item.Name, out int index))
                {
                    return false;
                }

                arguments.Add((width - 1 - index, i));
            }

            int handler = Label();
            int good = Label();
            int bad = Label();
            int exceptionEntry = Label();
            int invalid = Label();
            EmitBranchFrame(width, 0, 1);
            EnterCatch(width, handler);
            owner.EmitConstant(limit.Value, 2);
            owner.MoveToX0(XRegisterTag, first);
            owner.MoveRegister(
                XRegisterTag,
                second,
                XRegisterTag,
                1
            );
            var previous = EmitBranchCall(attempt, location);
            EndCatch(width, handler);
            EmitTupleArityGuard(0, 2, invalid);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            EmitAtomMatrixSelection(
                1,
                invalid,
                new[] { (success, good), (failed, bad), (caught, exceptionEntry) }
                .OrderBy(x => x.Item1, Comparer<Atom>.Create(CompareAtoms))
            );
            Mark(good);
            foreach (var move in arguments.OrderBy(x => x.Register == 0).ThenBy(x => x.Slot))
            {
                if (move.Register == 2)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        2,
                        XRegisterTag,
                        arguments.Count
                    );
                }

                ReloadOutgoingY(move.Slot, move.Register);
            }

            Continue(process, repeat);
            Mark(bad);
            ReloadOutgoingY(width - config - 1, 1);
            owner.MoveToX0(XRegisterTag, 2);
            owner.EmitConstant(trace, 2);
            Continue(report, resume);
            Mark(exceptionEntry);
            EmitOwnedRecordHeap(3 + ConsHeapWords, 3);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(tag.Value);
            owner.Operand(XRegisterTag, 2);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 1);
            owner.EmitConstant(description, 2);
            ReloadOutgoingY(width - saved - 1, 0);
            EmitTailLocal(owner.LocalCallTarget(leave.Function, 3, exit), 3, width + 1);
            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(choice));

            return true;

            void Continue(Expr.Call call, Expr.Call next)
            {
                var at = EmitBranchCall(call, previous);
                for (int i = 0; i < width; i++)
                {
                    ReloadOutgoingY(i, width - 1 - i);
                }

                EmitBranchTail(next, width + 1, at);
            }
        }

        private bool TryEmitConstantRecordReport(FunctionDefinition function)
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b, Erlang.Pattern.Variable c],
                        Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable data, Value: var nested },
                        Expr.Match { Pattern: Erlang.Pattern.Variable record, Value: var built },
                        Expr.Call
                            {
                                Arguments: [Expr.Variable input, Expr.Call
                                {
                                    Arguments: [Expr.Literal selector,
                            Expr.Variable reason, Expr.Variable metadata, Expr.Variable source]
                                } describe]
                            } report,
                        Expr.Call { Arguments: [Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable value] }] } finish]
                        }
                    }]
                || !DistinctBindings(
                    a,
                    b,
                    c,
                    data,
                    record
                ) || input.Name != a.Name || reason.Name != b.Name || source.Name != c.Name
                || metadata.Name != record.Name || value.Name != b.Name || ReadProjectionFields(nested) is not { } fields
                || !AttributeLiteral.TryNormalizeConstant(new Expr.Tuple(fields), out var constant) || ReadProjectionFields(built) is not { } layout
                || !TryResolveOrdinaryCallTarget(describe, out _) || !TryResolveOrdinaryCallTarget(report, out _)
                || !TryResolveOrdinaryCallTarget(finish, out _, allowControlTransfer: true))
            {
                return false;
            }

            var items = new List<Term?>();
            foreach (var member in layout)
            {
                if (member is Expr.Variable v && v.Name == a.Name)
                {
                    items.Add(null);
                }
                else if (member is Expr.Variable variable && variable.Name == data.Name)
                {
                    items.Add(constant);
                }
                else if (AttributeLiteral.TryNormalizeConstant(member, out var literal))
                {
                    items.Add(literal);
                }
                else
                {
                    return false;
                }
            }

            EmitFrameAllocation(3, 2, items.Count + 1);
            SaveOutgoingX(1, 0);
            SaveOutgoingX(0, 1);
            owner.EmitTupleHeader(XRegisterTag, items.Count);
            foreach (var member in items)
            {
                if (member is null)
                {
                    owner.Operand(XRegisterTag, 0);
                }
                else
                {
                    owner.LiteralOperand(member);
                }
            }

            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                3
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            owner.EmitConstant(selector.Value, 0);
            var at = EmitBranchCall(describe, location);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(1, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 1);
            at = EmitBranchCall(report, at);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(tag.Value);
            owner.Operand(YRegisterTag, 0);
            EmitBranchTail(finish, 1, at);

            return true;
        }
    }
}
