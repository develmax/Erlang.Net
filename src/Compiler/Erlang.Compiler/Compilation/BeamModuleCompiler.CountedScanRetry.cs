using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Close private argument edges over forwarding wrappers and a
        // monotone counter. Positive increments need a real seed; neither an
        // escaped fun nor a recursive edge by itself establishes a proof.
        private bool HasForwardedScanFact(FunctionDefinition root, int position, bool positive)
        {
            bool seeded = false;
            var seen = new HashSet<(string, int, int)>();
            var work = new Queue<(FunctionDefinition, int)>();
            work.Enqueue((root, position));
            while (work.TryDequeue(out var item))
            {
                var (current, column) = item;
                if (!seen.Add((current.Name, current.Arity, column)))
                {
                    continue;
                }

                if (!CanEmitClosedTryTuple(current) || !HasOnlyLocalCalls(
                    current,
                    current.Arity,
                    (caller, call) =>
                    {
                        var operand = call.Arguments[column];
                        if (positive ? operand is Expr.Literal { Value: Integer n } && n.Value > 0
                            : operand is Expr.Literal { Value: Atom })
                        {
                            seeded = true;

                            return true;
                        }

                        var row = caller.Clauses.FirstOrDefault(candidate => HasUnshadowedInvocation(candidate, call));
                        if (row is null)
                        {
                            return false;
                        }

                        bool measure = false;
                        if (positive && operand is Expr.Binary
                            {
                                Operator: ErlangOperators.Plus,
                                Left: Expr.Variable initial,
                                Right: Expr.Literal { Value: Integer step }
                            } && step.Value > 0)
                        {
                            operand = initial;
                        }
                        else if (positive && operand is Expr.Call { Arguments: [Expr.Variable list] }
                            && IsDirectStateBif(operand, AutoImportNames.Length, list.Name))
                        {
                            operand = list;
                            measure = true;
                        }

                        if (operand is not Expr.Variable variable || variable.Name == VariableScopeNames.Wildcard)
                        {
                            return false;
                        }

                        int index = Array.FindIndex(row.Patterns.ToArray(), p => p is Erlang.Pattern.Variable input && input.Name == variable.Name);
                        if (index < 0)
                        {
                            return false;
                        }
                        if (measure)
                        {
                            seeded = true;

                            return owner.HasNonemptyListEntryFact((caller.Name, caller.Arity), index);
                        }

                        work.Enqueue((caller, index));

                        return true;
                    }
                ))
                {
                    return false;
                }
            }

            return seeded;
        }

        private EntryCall? ReadHeadSplitTail(Expr.Call call, string[] saved)
        {
            if (IsApplyBif(call) && call.Arguments.All(a => a is Expr.Variable))
            {
                var moves = new List<(int Destination, int Source)>();
                foreach (var variable in call.Arguments.Cast<Expr.Variable>())
                {
                    int index = Array.IndexOf(saved, variable.Name);
                    if (index < 0)
                    {
                        return null;
                    }

                    moves.Add((moves.Count, index));
                }

                return new EntryCall(
                    call,
                    ErlangModuleNames.Module,
                    [],
                    [],
                    moves
                );
            }

            return ReadEntryCall(call, [], saved);
        }

        private bool TryEmitCountedScanRetry(FunctionDefinition function)
        {
            if (function.Clauses is not
                [
                    _,
                {
                    Guard: null, Patterns: [var nil, ..],
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Tuple
                        {
                            Items: [Expr.Literal { Value: Atom tag }, Expr.Tuple { Items: [Expr.Variable x, Expr.Variable y] }]
                        }]
                    } fail
                } equal,
                { Guard: null, Patterns: [var emptyPattern, ..], Body: Expr.Call retry } otherwise
                ]
                || !IsEmptyListPattern(nil) || !IsEmptyListPattern(emptyPattern)
                || equal.Patterns.Skip(1).Any(p => p is not Erlang.Pattern.Variable)
                || otherwise.Patterns.Skip(1).Any(p => p is not Erlang.Pattern.Variable)
                || !TryResolveOrdinaryCallTarget(fail, out var fm, allowControlTransfer: true)
                || !TryResolveOrdinaryCallTarget(retry, out var tm)
                || ReadHeadSplitFrame(function) is not { } plan || !ReadBooleanBranches(plan.Decision, out var yes, out var no)
                || yes is not Expr.Call found || no is not Expr.Call advance
                || ReadHeadSplitTail(found, plan.Saved) is not { } accept
                || ReadHeadSplitTail(advance, plan.Saved) is not { } more)
            {
                return false;
            }

            // Factor the empty-list test only when the first nil row adds
            // exactly one equality and the next nil row is unconditional.
            string[] names = [VariableScopeNames.Wildcard, .. otherwise.Patterns.Skip(1).Cast<Erlang.Pattern.Variable>().Select(v => v.Name)];
            if (names.Distinct(StringComparer.Ordinal).Count() != names.Length)
            {
                return false;
            }
            var columns = new Dictionary<string, int>(StringComparer.Ordinal);
            int left = -1;
            int right = -1;
            for (int index = 1; index < equal.Patterns.Count; index++)
            {
                var variable = (Erlang.Pattern.Variable)equal.Patterns[index];
                if (variable.Name != VariableScopeNames.Wildcard && !columns.TryAdd(variable.Name, index))
                {
                    if (right >= 0)
                    {
                        return false;
                    }
                    left = columns[variable.Name];
                    right = index;
                }
            }

            if (right < 0 || !columns.TryGetValue(x.Name, out int a) || !columns.TryGetValue(y.Name, out int b))
            {
                return false;
            }

            // The two fresh arguments are constructed in place. Every
            // outstanding argument must still name its original register.
            var moves = new List<(int Destination, int Source)>();
            var constants = new List<(int Destination, Term Value)>();
            int cons = -1;
            int head = -1;
            int counter = -1;
            Expr.Binary? add = null;
            for (int dest = 0; dest < retry.Arguments.Count; dest++)
            {
                var argument = retry.Arguments[dest];
                if (argument is Expr.List { Items: [Expr.Variable h], Tail: Expr.Variable rest }
                    && cons < 0 && Array.IndexOf(names, rest.Name) == dest && dest > 0)
                {
                    cons = dest;
                    head = Array.IndexOf(names, h.Name);
                }
                else if (argument is Expr.Binary
                {
                    Operator: ErlangOperators.Plus, Left: Expr.Variable value, Right: Expr.Literal { Value: Integer step }
                } sum && counter < 0 && step.Value > 0 && dest > 0 && Array.IndexOf(names, value.Name) == dest)
                {
                    counter = dest;
                    add = sum;
                }
                else if (argument is Expr.Variable source && Array.IndexOf(names, source.Name) is > 0)
                {
                    int input = Array.IndexOf(names, source.Name);
                    if (input != dest)
                    {
                        moves.Add((dest, input));
                    }
                }
                else if (AttributeLiteral.TryNormalizeConstant(argument, out var literal))
                {
                    constants.Add((dest, literal));
                }
                else
                {
                    return false;
                }
            }

            if (add is null || head < 1 || head == counter
                || moves.Any(m => m.Source == counter || m.Source == cons)
                || moves.Select(m => m.Source).Distinct().Count() != moves.Count
                || !HasForwardedScanFact(function, right, positive: false)
                || !HasForwardedScanFact(function, counter, positive: true))
            {
                return false;
            }

            int failure = owner.nextLabel - 2;
            int success = Label();
            int next = Label();
            int empty = Label();
            int restart = Label();
            int invalid = Label();
            var at = EmitHeadSplitPredicate(plan, empty);
            EmitBooleanSelector(success, next, invalid);
            owner.EmitOrderedTailMoves(accept.Moves, accept.Constants, accept.SavedInputs);
            EmitPreparedFrameTail(accept, at, plan.Saved.Length);
            Mark(next);
            owner.EmitOrderedTailMoves(more.Moves, more.Constants, more.SavedInputs);
            EmitPreparedFrameTail(more, at, plan.Saved.Length);

            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            owner.Op(ExactEqualTest, LabelTag, restart);
            owner.EmitTypedRegister(right, AtomTypeBits);
            owner.Operand(XRegisterTag, left);
            EmitOwnedRecordHeap(6, Math.Max(a, b) + 1);
            EmitTaggedArgumentPair(
                tag,
                XRegisterTag,
                a,
                b
            );
            EmitRegisterTailTarget(fail with { Module = fm }, 1);

            Mark(restart);
            var previous = location;
            owner.EmitArithmeticLine(add.SourceLine, ref previous);
            owner.Op(GcBifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, function.Arity);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, add.Operator, 2));
            owner.EmitTypedRegister(counter, IntegerTypeBits, lower: 1);
            owner.LiteralOperand(((Expr.Literal)add.Right).Value);
            owner.Operand(XRegisterTag, counter);
            EmitOwnedRecordHeap(ConsHeapWords, function.Arity);
            EmitBranchCons(() => owner.Operand(XRegisterTag, head), cons, cons);
            owner.EmitOrderedTailMoves(moves, constants);
            EmitRegisterTailTarget(retry with { Module = tm }, retry.Arguments.Count, previous);

            EmitBooleanCaseFailure(invalid, CaseSourceLocation(plan.Decision));

            return true;
        }
    }
}
