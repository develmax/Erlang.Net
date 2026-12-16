using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitCheckedStartup(FunctionDefinition function)
        {
            if (function.Arity != 2)
            {
                return false;
            }
            if (recursiveClosure is { SelfName: null, GuardFailure: null, CaptureCount: 1 }
                && function.Clauses is [
                {
                    Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Tuple
                        {
                            Items: [
                        Erlang.Pattern.Variable key, Erlang.Pattern.Variable value]
                        }, Erlang.Pattern.Variable ignored]
                    },
                        Erlang.Pattern.Variable selector],
                    Guard: Expr.Binary { Operator: ErlangOperators.ExactEqual, Left: Expr.Variable a, Right: Expr.Variable b },
                    Body: Expr.Call action
                },
                { Guard: null, Patterns: var fallback, Body: Expr.Literal miss }]
                && DistinctBindings(key, value, selector) && IndependentVariables(
                    [ignored],
                    key,
                    value,
                    selector
                )
                && IndependentVariables(fallback) && a.Name == key.Name && b.Name == selector.Name
                && MatchesVariables(action.Arguments, key, value) && TryResolveOrdinaryCallTarget(action, out _))
            {
                int skip = Label();
                owner.EmitTupleCheck(0, 2, skip);
                owner.EmitTuplePart(0, 0, 0);
                owner.EmitTupleCheck(0, 2, skip);
                owner.EmitTuplePart(0, 0, 2);
                owner.Op(ExactEqualTest, LabelTag, skip);
                owner.Operand(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 1);
                owner.EmitTuplePart(0, 1, 1);
                owner.MoveToX0(XRegisterTag, 2);
                EmitPreparedTail(action, location);
                Mark(skip);
                owner.EmitLiteralReturn(miss.Value);

                return true;
            }

            if (recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [
                    Erlang.Pattern.Variable first, Erlang.Pattern.Variable second], Body: Expr.Sequence { Items: [var begin, Expr.Case choice] }
                }]
                || !DistinctBindings(first, second))
            {
                return false;
            }

            if (begin is Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable name, Value: Expr.Binary
                    {
                        Operator: ErlangOperators.Append, Left: Expr.Literal prefix, Right: Expr.Call convert
                    } append
                }
                && choice.Value is Expr.Call query && ReadBooleanBranches(choice, out var yes, out var no)
                && yes is Expr.Literal done && no is Expr.Sequence
                {
                    Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable context, Value: Expr.Call { Arguments.Count: 0 } read },
                    Expr.Call
                    {
                        Arguments: [Expr.Fun
                        {
                            SelfName: null, Clauses: [
                            {
                                Guard: null, Patterns.Count: 0,
                                Body: Expr.Call { Arguments: { Count: 4 } inputs }
                            }]
                        } lambda]
                    } start]
                }
                && DistinctBindings(
                    first,
                    second,
                    name,
                    context
                ) && MatchesVariables(convert.Arguments, second)
                && MatchesVariables(query.Arguments, name) && inputs.All(arg => arg is Expr.Variable)
                && inputs.Cast<Expr.Variable>().Select(item => item.Name).ToHashSet(StringComparer.Ordinal)
                    .SetEquals([first.Name, second.Name, name.Name, context.Name])
                && new[] { convert, query, read }.All(call => TryResolveOrdinaryCallTarget(call, out _))
                && (TryResolveOrdinaryCallTarget(start, out _) || start.Function == AutoImportNames.SpawnLink && owner.ResolvesErlangBif(start)))
            {
                int positive = Label();
                int negative = Label();
                int invalid = Label();
                EmitBranchFrame(2, 1);
                owner.MoveToX0(XRegisterTag, 1);
                var at = EmitBranchCall(convert, location);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(prefix.Value, 0);
                owner.EmitArithmeticLine(append.SourceLine, ref at);
                EmitAppend();
                SaveOutgoingX(0, 0);
                at = EmitBranchCall(query, at);
                EmitBooleanSelector(positive, negative, invalid);
                owner.EmitConstant(done.Value, 0);
                owner.EmitFrameReturn(3);
                Mark(negative);
                at = EmitBranchCall(read, at);
                var old = variables;
                var order = entryCaptureOrder;
                variables = new Dictionary<string, int>(StringComparer.Ordinal) { [first.Name] = 2, [second.Name] = 1, [name.Name] = 0 };
                bool earlier = string.CompareOrdinal(context.Name, name.Name) < 0;
                entryCaptureOrder = new Dictionary<string, int>(StringComparer.Ordinal)
                {
                    [first.Name] = 0,
                    [second.Name] = 1,
                    [context.Name] = earlier ? 2 : 3,
                    [name.Name] = earlier ? 3 : 2
                };
                owner.EmitClosureAllocation(4, 1, 1);
                EmitGeneralClosure(lambda, heapChecked: true, x0Capture: context.Name);
                entryCaptureOrder = order;
                variables = old;
                EmitBranchTail(start, 3, at);
                Mark(invalid);
                EmitCaseEnd(CaseSourceLocation(choice));

                return true;
            }

            if (begin is not Expr.Call { Arguments: [Expr.Variable source, var argument] } before
                || choice is not
                {
                    Value: Expr.Call
                    {
                        Arguments: [Expr.Tuple
                        {
                            Items: [
                    Expr.Literal operation, Expr.Variable input, Expr.Literal options]
                        }]
                    } ask, Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                            Erlang.Pattern.Literal { Value: Atom ok }, Erlang.Pattern.Variable data]
                        }],
                        Body: Expr.Sequence
                        {
                            Items: [Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: Expr.Call combine },
                                Expr.Call { Arguments: [Expr.Variable target, var constant] } after, Expr.Variable returned]
                        }
                    },
                    { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom absent }], Body: Expr.Call other }]
                }
                || !DistinctBindings(
                    first,
                    second,
                    data,
                    result
                ) || source.Name != first.Name || input.Name != second.Name
                || target.Name != first.Name || returned.Name != result.Name || !MatchesVariables(
                    combine.Arguments,
                    first,
                    second,
                    data
                )
                || !MatchesVariables(other.Arguments, first) || !AttributeLiteral.TryNormalizeConstant(argument, out var initial)
                || !AttributeLiteral.TryNormalizeConstant(constant, out var final)
                || new[] { before, ask, combine, after, other }.Any(call => !TryResolveOrdinaryCallTarget(call, out _)))
            {
                return false;
            }

            int missing = Label();
            int bad = Label();
            EmitBranchFrame(2, 0);
            owner.EmitConstant(initial, 1);
            var previous = EmitBranchCall(before, location);
            EmitOwnedRecordHeap(4, 0);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(operation.Value);
            owner.Operand(YRegisterTag, 0);
            owner.LiteralOperand(options.Value);
            previous = EmitBranchCall(ask, previous);
            EmitCheckedPairSelector(ok, missing, bad);
            owner.EmitTuplePart(0, 1, 2);
            ReloadOutgoingY(0, 1);
            EmitRangeTrim(1, 1);
            ReloadOutgoingY(0, 0);
            var used = EmitBranchCall(combine, previous);
            owner.Op(Swap, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitConstant(final, 1);
            EmitBranchCall(after, used);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);
            Mark(missing);
            owner.EmitAtomTest(0, absent.Name, bad);
            ReloadOutgoingY(1, 0);
            EmitBranchTail(other, 2, previous);
            Mark(bad);
            EmitCaseEnd(CaseSourceLocation(choice));

            return true;
        }
    }
}
