using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitTupleImports(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure)
            {
                return false;
            }

            return function.Arity switch
            {
                0 => TryEmitConditionalStart(function),
                1 => TryEmitTupleValidator(function) || TryEmitValidatedMap(function) || TryEmitAcquiredRead(function),
                3 => TryEmitPositionMembership(function, failure),
                _ => false
            };
        }

        private static SortedSet<int>? ReadTupleValidator(FunctionDefinition function)
        {
            if (function.Arity != 1 || function.Clauses.Count < 3 || function.Clauses[^1] is not
                { Patterns: [Erlang.Pattern.Variable], Guard: null, Body: Expr.Call { Arguments: [Expr.Literal] } })
            {
                return null;
            }

            var widths = new SortedSet<int>();
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (row is not { Patterns: [Erlang.Pattern.Tuple tuple], Guard: null, Body: Expr.Tuple returned }
                    || !IndependentVariables(tuple.Items) || tuple.Items.Any(IsWildcard)
                    || !MatchesVariables(returned.Items, tuple.Items.Cast<Erlang.Pattern.Variable>().ToArray()) || !widths.Add(tuple.Items.Count))
                {
                    return null;
                }
            }

            return widths;
        }

        private bool TryEmitTupleValidator(FunctionDefinition function)
        {
            if (ReadTupleValidator(function) is not { } widths || function.Clauses[^1].Body is not Expr.Call
                { Arguments: [Expr.Literal reason] } error || !TryResolveOrdinaryCallTarget(error, out _, allowControlTransfer: true))
            {
                return false;
            }

            int keep = Label();
            int reject = Label();
            owner.EmitTupleArityDispatch(reject, widths.Select(width => (width, keep)).ToArray());
            Mark(keep);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);
            Mark(reject);
            owner.EmitConstant(reason.Value, 0);
            EmitPreparedTail(error, location);

            return true;
        }

        private bool TryEmitValidatedMap(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable source], Guard: null, Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Call { Arguments.Count: 0 } setup, Expr.Case
                        {
                            Value: Expr.Call read, Clauses: [
                            {
                                Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom ok }, Erlang.Pattern.Tuple
                                    { Items: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right] }]
                                }], Guard: null,
                                Body: Expr.Sequence
                                {
                                    Items: [Expr.Match
                                    {
                                        Pattern: Erlang.Pattern.Variable items,
                                        Value: Expr.Call
                                        {
                                            Arguments: [Expr.Call
                                            {
                                                Arguments: [
                                    Expr.FunctionReference reference, Expr.Variable list]
                                            } map]
                                        } fold
                                    },
                                Expr.Call
                                    {
                                        Module: null, DynamicRemote: false, Arguments: [Expr.Call
                                        { Arguments: [Expr.Variable filtered, Expr.Variable data, var empty] } merge]
                                    } finish]
                                }
                            },
                            { Patterns: [Erlang.Pattern.Variable other], Guard: null, Body: Expr.Variable same }]
                        }]
                    }
                }]
                || !DistinctBindings(
                    source,
                    left,
                    right,
                    items
                ) || !DistinctBindings(source, other)
                || other.Name != same.Name || !MatchesVariables(read.Arguments, source) || left.Name != list.Name
                || items.Name != filtered.Name || right.Name != data.Name || !IsNilExpression(empty)
                || !TryResolveOrdinaryCallTarget(setup, out _) || !TryResolveOrdinaryCallTarget(read, out _)
                || !TryResolveOrdinaryCallTarget(map, out _) || !TryResolveOrdinaryCallTarget(fold, out _)
                || !TryResolveOrdinaryCallTarget(merge, out _) || !entries.TryGetValue((finish.Function, 1), out int destination)
                || !entries.TryGetValue((reference.Name, reference.Arity), out int target))
            {
                return false;
            }

            int leave = Label();
            EmitBranchFrame(1, 0);
            var at = EmitBranchCall(setup, location);
            ReloadOutgoingY(0, 0);
            owner.EmitSlotKills([0]);
            at = EmitBranchCall(read, at);
            owner.EmitCatchTagTest(0, ok.Name, leave);
            owner.EmitTuplePart(0, 1, 1);
            EmitTupleArityGuard(1, 2, leave);
            owner.EmitClosureAllocation(0, 2, 1);
            SaveRequestField(1, 1, 0);
            owner.EmitDeclaredFunctionReference(reference, target, 0);
            owner.EmitTuplePart(1, 0, 1);
            at = EmitBranchCall(map, at);
            at = EmitBranchCall(fold, at);
            owner.EmitConstant(Nil.Value, 2);
            ReloadOutgoingY(0, 1);
            EmitRangeTrim(1, 0);
            EmitBranchCall(merge, at);
            EmitTailLocal(owner.LocalCallTarget(finish.Function, 1, destination), 1, 0);
            Mark(leave);
            owner.EmitFrameReturn(1);

            return true;
        }

        private bool TryEmitConditionalStart(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [], Guard: null, Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [] } check,
                        Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom first }], Body: Expr.Literal current },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom second }], Body: Expr.Case
                            { Value: Expr.Call { Arguments: [Expr.Call { Arguments: [var literal] } path] } exists } decision
                        }]
                    } outer
                }]
                || first.Equals(second) || !first.Equals(current.Value) || !AttributeLiteral.TryNormalizeConstant(literal, out var value)
                || !ReadBooleanBranches(decision, out var yes, out var no) || yes is not Expr.Call { Arguments: [] } normal
                || no is not Expr.Sequence
                {
                    Items: [Expr.Call
                    {
                        Arguments: [Expr.List
                        {
                            Items: [Expr.Call
                            {
                                Function: AutoImportNames.Node,
                                Arguments: []
                            } node], Tail: null
                        }]
                    } prepare, Expr.Call { Arguments: [] } retry]
                }
                || !owner.ResolvesErlangBif(node) || !TryResolveOrdinaryCallTarget(check, out _)
                || !TryResolveOrdinaryCallTarget(path, out _) || !TryResolveOrdinaryCallTarget(exists, out _)
                || !TryResolveOrdinaryCallTarget(normal, out _) || !TryResolveOrdinaryCallTarget(prepare, out _)
                || !TryResolveOrdinaryCallTarget(retry, out _))
            {
                return false;
            }

            int done = Label();
            int next = Label();
            int ready = Label();
            int setup = Label();
            int bad = Label();
            int invalid = Label();
            EmitFrameAllocation(0, 0);
            var at = EmitBranchCall(check, location);
            EmitAtomMatrixSelection(0, invalid, new[] { (first, done), (second, next) }
                .OrderBy(x => x.Item1, Comparer<Atom>.Create(CompareAtoms)));
            Mark(done);
            owner.EmitFrameReturn();
            Mark(next);
            owner.EmitConstant(value, 0);
            at = EmitBranchCall(path, at);
            at = EmitBranchCall(exists, at);
            EmitBooleanSelector(ready, setup, bad);
            EmitBranchTail(normal, 0, at);
            Mark(setup);
            EmitOwnedRecordHeap(ConsHeapWords, 0);
            owner.Op(BifZero, BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, node.Function, 0));
            owner.Operand(XRegisterTag, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            at = EmitBranchCall(prepare, at);
            EmitBranchTail(retry, 0, at);
            Mark(bad);
            EmitCaseEnd(CaseSourceLocation(decision));
            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(outer));

            return true;
        }

        private sealed record AcquiredRead(
            Expr.Call Open,
            Term Option,
            Atom Tag,
            Expr.Call Read,
            Term Seed,
            Term Initial,
            Expr.Call Close,
            Term Missing
        );

        private AcquiredRead? ReadAcquiredUse(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable input], Guard: null, Body: Expr.Case
                    {
                        Value: Expr.Call
                        { Arguments: [Expr.Variable source, var mode] } open, Clauses: [
                        {
                            Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable handle] }], Guard: null,
                            Body: Expr.Sequence
                            {
                                Items: [Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Variable result, Value: Expr.Call
                                    {
                                        Arguments: [
                            Expr.Variable resource, Expr.Variable arg, var seed, var initial]
                                    } read
                                }, Expr.Call close, Expr.Variable returned]
                            }
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: var fallback }]
                    }
                }]
                || !DistinctBindings(input, handle, result) || input.Name == other.Name || input.Name != source.Name
                || resource.Name != handle.Name || arg.Name != input.Name || result.Name != returned.Name || !MatchesVariables(close.Arguments, handle)
                || !TryResolveOrdinaryCallTarget(open, out _) || !TryResolveOrdinaryCallTarget(read, out _) || !TryResolveOrdinaryCallTarget(close, out _)
                || !AttributeLiteral.TryNormalizeConstant(mode, out var option) || !AttributeLiteral.TryNormalizeConstant(seed, out var start)
                || !AttributeLiteral.TryNormalizeConstant(initial, out var value) || !AttributeLiteral.TryNormalizeConstant(fallback, out var missing))
            {
                return null;
            }

            return new(
                open,
                option,
                tag,
                read,
                start,
                value,
                close,
                missing
            );
        }

        private bool TryEmitAcquiredRead(FunctionDefinition function)
        {
            if (ReadAcquiredUse(function) is not { } plan)
            {
                return false;
            }

            int miss = Label();
            EmitBranchFrame(1, 1);
            owner.EmitConstant(plan.Option, 1);
            var at = EmitBranchCall(plan.Open, location);
            owner.EmitCatchTagTest(0, plan.Tag.Name, miss);
            SaveRequestField(0, 1, 0);
            owner.EmitConstant(plan.Seed, 2);
            ReloadOutgoingY(1, 1);
            owner.EmitConstant(plan.Initial, 3);
            owner.EmitSlotKills([1]);
            ReloadOutgoingY(0, 0);
            at = EmitBranchCall(plan.Read, at);
            SaveOutgoingX(0, 1);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 1);
            EmitBranchCall(plan.Close, at);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);
            Mark(miss);
            owner.EmitConstant(plan.Missing, 0);
            owner.EmitFrameReturn(2);

            return true;
        }

        private bool TryEmitPositionMembership(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable set, Erlang.Pattern.List { Items: [Erlang.Pattern.Variable h], Tail: Erlang.Pattern.Variable t }, Erlang.Pattern.Variable acc],
                    Guard: null, Body: Expr.Case
                    {
                        Value: Expr.Call
                        {
                            Module: ListModuleNames.Module, DynamicRemote: false,
                            Function: ListModuleNames.Member, Arguments: [Expr.Call
                            {
                                Function: AutoImportNames.Element,
                                Arguments: [Expr.Literal { Value: Integer index }, Expr.Variable subject]
                            } element, Expr.Variable table]
                        } contains
                    } choice
                },
                { Patterns: [Erlang.Pattern.Variable unused, var nil, Erlang.Pattern.Variable last], Guard: null, Body: Expr.Call finish }]
                || !DistinctBindings(
                    set,
                    h,
                    t,
                    acc
                ) || table.Name != set.Name || subject.Name != h.Name || !owner.ResolvesErlangBif(element)
                || !ReadBooleanBranches(choice, out var keep, out var include)
                || keep is not Expr.Call { Module: null, DynamicRemote: false } skip || !MatchesVariables(
                    skip.Arguments,
                    set,
                    t,
                    acc
                )
                || include is not Expr.Call
                {
                    Module: null, DynamicRemote: false, Arguments: [Expr.Variable a, Expr.Variable b,
                    Expr.List { Items: [Expr.Variable item], Tail: Expr.Variable saved }]
                } retain
                || skip.Function != function.Name || retain.Function != function.Name || !entries.TryGetValue((function.Name, 3), out int entry)
                || a.Name != set.Name || b.Name != t.Name || item.Name != h.Name || saved.Name != acc.Name
                || unused.Name == last.Name || IsWildcard(last) || !IsEmptyListPattern(nil) || !MatchesVariables(finish.Arguments, last)
                || !TryResolveOrdinaryCallTarget(finish, out _))
            {
                return false;
            }

            int add = Label();
            int end = Label();
            owner.EmitNonemptyList(1, end);
            owner.EmitListParts(
                1,
                XRegisterTag,
                3,
                XRegisterTag,
                1
            );
            owner.EmitCallLine(element, location);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, element.Function, 2));
            owner.LiteralOperand(index);
            owner.Operand(XRegisterTag, 3);
            owner.Operand(XRegisterTag, 4);
            EmitFrameAllocation(5, 4);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(2, 2);
            SaveOutgoingX(0, 3);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.MoveToX0(XRegisterTag, 4);
            EmitBranchCall(contains, CallLocation(element, location));
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, add);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(2, 2);
            ReloadOutgoingY(3, 0);
            EmitTailLocal(owner.LocalCallTarget(function.Name, 3, entry), 3, 4);
            Mark(add);
            EmitOwnedRecordHeap(ConsHeapWords, 0);
            owner.Op(PutList, YRegisterTag, 0);
            owner.Operand(YRegisterTag, 2);
            owner.Operand(XRegisterTag, 2);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(3, 0);
            EmitTailLocal(owner.LocalCallTarget(function.Name, 3, entry), 3, 4);
            Mark(end);
            owner.Op(IsNil, LabelTag, failure);
            owner.Operand(XRegisterTag, 1);
            owner.MoveToX0(XRegisterTag, 2);
            EmitPreparedTail(finish, location);

            return true;
        }
    }
}
