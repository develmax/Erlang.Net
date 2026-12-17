using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record LinearColumnFork(
            Expr.Fun Closure,
            Dictionary<string, LinearBinding> Captures,
            LinearBinding Selector,
            Atom Key,
            LinearOperand First,
            LinearOperand Second
        );

        private sealed class SelectedLinearRow
        {
            public List<LinearBinding> Values { get; } = [];
            public List<LinearStage> Stages { get; } = [new()];
            public Dictionary<int, LinearColumnFork> Forks { get; } = [];
            public int Width
            {
                get; set;
            }
        }

        private bool TryEmitSelectedLinearRows(FunctionDefinition function)
        {
            if (function.IsInlineFailure || !CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null
                || function.Arity + 2 >= FirstReservedXRegister
                || function.Clauses is not [
                { Guard: null, Body: Expr.Sequence direct } fixedRow,
                {
                    Guard: null, Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable title, Value: Expr.Case
                            {
                                Value: Expr.Variable selection,
                                Clauses: [
                                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom first }], Body: var a },
                                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom second }], Body: var b }]
                            } test
                        }, ..]
                    } shared
                } commonRow]
                || selection.Name == VariableScopeNames.Wildcard || !IndependentVariables(commonRow.Patterns, title) || IsWildcard(title)
                || !TryFoldSourceConstant(a, out var left) || !TryFoldSourceConstant(b, out var right)
                || first.Equals(second))
            {
                return false;
            }

            int column = FindAtomParameter(commonRow.Patterns, selection.Name);
            if (column < 0 || fixedRow.Patterns[column] is not Erlang.Pattern.Literal { Value: Atom key }
                || first.Equals(key) || second.Equals(key)
                || !IndependentVariables(fixedRow.Patterns.Where((_, index) => index != column))
                || ReadSelectedLinearRow(
                    fixedRow,
                    direct,
                    column,
                    null,
                    first,
                    second
                ) is not { } fixedPlan
                || ReadSelectedLinearRow(
                    commonRow,
                    shared,
                    column,
                    title,
                    first,
                    second
                ) is not { } sharedPlan)
            {
                return false;
            }

            // The decision dominates the join. Only entry arguments crossing
            // at least one call on some path are saved before the split.
            int arity = function.Arity;
            int[] saved = Enumerable.Range(0, arity)
                .Where(i => fixedPlan.Values[i].Last > 0 || sharedPlan.Values[i].Last > 0).ToArray();
            if (!LayoutSelectedLinearRow(fixedPlan, saved) || !LayoutSelectedLinearRow(sharedPlan, saved))
            {
                return false;
            }

            int width = Math.Max(fixedPlan.Width, sharedPlan.Width);
            if (width >= FirstReservedXRegister)
            {
                return false;
            }

            int load = Label();
            int separate = Label();
            int alternative = Label();
            int join = Label();
            int invalid = Label();
            EmitFrameAllocation(arity, width);
            EmitFrameInitialization(0, width - saved.Length);
            for (int i = saved.Length - 1; i >= 0; i--)
            {
                SaveOutgoingX(saved[i], width - i - 1);
            }

            bool reverse = TermOrder.Compare(first, second, exact: true) < 0;
            EmitLiteralBranches(
                column,
                invalid,
                (key, separate),
                (first, reverse ? alternative : load),
                (second, reverse ? load : alternative)
            );
            Mark(load);
            owner.EmitConstant(reverse ? right : left, column);
            JumpTo(join);
            Mark(separate);
            EmitSelectedLinearRow(fixedPlan, width, saved);
            Mark(alternative);
            owner.EmitConstant(reverse ? left : right, column);
            Mark(join);
            EmitSelectedLinearRow(sharedPlan, width, saved);
            Mark(invalid);
            if (test.SourceLine > 0)
            {
                owner.EmitLine(new(test.PreprocessorFile ?? location.File, test.SourceLine));
            }
            owner.Op(CaseEnd, XRegisterTag, column);

            return true;
        }

        private SelectedLinearRow? ReadSelectedLinearRow(
            Clause clause,
            Expr.Sequence body,
            int column,
            Erlang.Pattern.Variable? title,
            Atom first,
            Atom second
        )
        {
            var plan = new SelectedLinearRow();
            var bindings = new Dictionary<string, LinearBinding>(StringComparer.Ordinal);
            var constants = new Dictionary<string, Term>(StringComparer.Ordinal);
            var scope = new HashSet<string>(StringComparer.Ordinal);

            int Current() => plan.Stages.Count - 1;

            LinearBinding NewValue(int register = 0, bool input = false)
            {
                var binding = new LinearBinding(Current()) { Register = register, Resident = input };
                plan.Values.Add(binding);

                return binding;
            }

            for (int i = 0; i < clause.Patterns.Count; i++)
            {
                var value = NewValue(i, true);
                if (clause.Patterns[i] is Erlang.Pattern.Variable name && !IsWildcard(name))
                {
                    bindings.Add(name.Name, value);
                    scope.Add(name.Name);
                }
            }

            if (title is not null)
            {
                bindings.Add(title.Name, NewValue(column, true));
                scope.Add(title.Name);
            }

            for (int i = title is null ? 0 : 1; i < body.Items.Count - 1; i++)
            {
                Expr step = body.Items[i];
                if (step is Expr.Match { Pattern: Erlang.Pattern.Variable callback, Value: Expr.Fun { SelfName: null } closure })
                {
                    if (title is null || i + 3 >= body.Items.Count || !ReadFork(
                        callback,
                        closure,
                        body.Items[i + 1],
                        body.Items[i + 2]
                    ))
                    {
                        return null;
                    }
                    i += 2;
                    continue;
                }

                if (step is Expr.Match assign)
                {
                    if (assign.Pattern is Erlang.Pattern.Variable constant && !IsWildcard(constant)
                        && TryFoldSourceConstant(SubstituteConstants(assign.Value, constants), out var literal))
                    {
                        if (!scope.Add(constant.Name))
                        {
                            return null;
                        }
                        constants.Add(constant.Name, literal);
                        continue;
                    }
                    if (assign.Value is not Expr.Call call || Visit(call)?.Value is not { } result)
                    {
                        return null;
                    }
                    if (IsEffectWildcard(assign.Pattern))
                    {
                        continue;
                    }
                    if (assign.Pattern is Erlang.Pattern.Variable name && scope.Add(name.Name))
                    {
                        bindings.Add(name.Name, result);
                        continue;
                    }
                    if (assign.Pattern is not Erlang.Pattern.Tuple tuple || tuple.Items.Count == 0
                        || !HasFixedCallResult(call, exit => exit is Expr.Tuple returned && returned.Items.Count == tuple.Items.Count))
                    {
                        return null;
                    }

                    foreach (var field in tuple.Items)
                    {
                        if (field is not Erlang.Pattern.Variable part || IsWildcard(part) || !scope.Add(part.Name))
                        {
                            return null;
                        }

                        var child = NewValue();
                        bindings.Add(part.Name, child);
                        plan.Stages[^1].Children.Add(child);
                    }
                }
                else if (step is not Expr.Call || Visit(step) is null)
                {
                    return null;
                }
            }

            if (body.Items.Count == 0 || ExpandStackRecords(body.Items[^1]) is not Expr.Tuple output
                || VisitItems(output.Items, false) is not { } fields || fields.Any(field => field.Fields is not null)
                || plan.Stages.Count < 2 || title is not null &&
                    (plan.Values[clause.Patterns.Count].Last != 0 || plan.Values[column].First == 0))
            {
                return null;
            }

            SetArguments(fields);

            return plan;

            void SetArguments(LinearOperand[] args)
            {
                plan.Stages[^1].Arguments = args;
                foreach (var arg in args)
                {
                    arg.Read(Current());
                }
            }

            LinearBinding Push(Expr.Call call)
            {
                plan.Stages[^1].Call = call;
                plan.Stages.Add(new());
                var result = NewValue();
                plan.Stages[^1].Incoming = result;

                return result;
            }

            LinearOperand[]? VisitItems(IReadOnlyList<Expr> expressions, bool allowCalls)
            {
                var operands = new LinearOperand[expressions.Count];
                for (int i = 0; i < expressions.Count; i++)
                {
                    if (Visit(expressions[i], allowCalls) is not { } item)
                    {
                        return null;
                    }
                    operands[i] = item;
                }

                return operands;
            }

            LinearOperand? Visit(Expr expression, bool allowCalls = true)
            {
                if (expression is Expr.Variable name && bindings.TryGetValue(name.Name, out var binding))
                {
                    return new(Value: binding);
                }
                if (TryFoldSourceConstant(SubstituteConstants(expression, constants), out var value))
                {
                    return new(Literal: value);
                }
                if (expression is Expr.Tuple tuple && VisitItems(tuple.Items, allowCalls) is { } fields)
                {
                    return new(Fields: fields);
                }
                if (expression is Expr.List { Tail: null } list && VisitItems(list.Items, allowCalls) is { } elements)
                {
                    Term tail = Nil.Value;
                    int end = elements.Length;
                    while (end > 0 && elements[end - 1].Literal is { } item)
                    {
                        tail = new Cons(item, tail);
                        end--;
                    }

                    return end == 0 ? new(Literal: tail) : new(Fields: elements[..end], Tail: tail);
                }
                if (allowCalls && expression is Expr.Call call && call.Arguments.Count + 2 < FirstReservedXRegister
                    && BindActionCall(ref call) && VisitItems(call.Arguments, true) is { } args)
                {
                    SetArguments(args);

                    return new(Value: Push(call));
                }

                return null;
            }

            bool ReadFork(
                Erlang.Pattern.Variable callback,
                Expr.Fun closure,
                Expr choice,
                Expr apply
            )
            {
                if (choice is not Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable list, Value: Expr.Case
                        {
                            Value: Expr.Variable selector,
                            Clauses: [
                            { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom left }], Body: var a },
                            { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom right }], Body: var b }]
                        }
                    }
                    || apply is not Expr.Match { Pattern: Erlang.Pattern.Variable name, Value: Expr.Call call }
                    || !DistinctBindings(callback, list, name)
                    || !bindings.TryGetValue(selector.Name, out var tested) || tested != plan.Values[column]
                    || !left.Equals(first) || !right.Equals(second)
                    || !MatchesVariables(call.Arguments, callback, list) || !BindActionCall(ref call)
                    || Visit(a, false) is not { } x || Visit(b, false) is not { } y)
                {
                    return false;
                }

                var captures = new Dictionary<string, LinearBinding>(StringComparer.Ordinal);
                try
                {
                    var visible = scope.ToDictionary(key => key, _ => (Term)Nil.Value, StringComparer.Ordinal);
                    foreach (string captured in ClosureCaptures.Capture(closure, visible).Keys)
                    {
                        if (!bindings.TryGetValue(captured, out var binding))
                        {
                            return false;
                        }
                        captures.Add(captured, binding);
                        binding.Read(Current());
                    }
                }
                catch (NotSupportedException)
                {
                    return false;
                }

                if (!scope.Add(callback.Name) || !scope.Add(list.Name) || !scope.Add(name.Name))
                {
                    return false;
                }

                tested.Read(Current());
                x.Read(Current());
                y.Read(Current());
                plan.Forks.Add(Current(), new(
                    closure,
                    captures,
                    tested,
                    left,
                    x,
                    y
                ));
                bindings.Add(name.Name, Push(call));

                return true;
            }
        }

        private static bool LayoutSelectedLinearRow(SelectedLinearRow plan, int[] saved)
        {
            // Intervals start at the copy out of X0 and end at the last
            // argument read. A final read can precede that copy in the same
            // stage. The move planner must prove it can perform that order.
            for (int i = 0; i < saved.Length; i++)
            {
                var value = plan.Values[saved[i]];
                if (value.Last > 0)
                {
                    value.Slot = i;
                    plan.Width = i + 1;
                }
            }

            for (int i = 1; i < plan.Stages.Count; i++)
            {
                var occupied = plan.Values.Where(v => v.Slot >= 0 && v.Last > i).Select(v => v.Slot).ToHashSet();
                foreach (var value in plan.Values)
                {
                    if (value.Start != i || value.Last <= i)
                    {
                        continue;
                    }

                    int slot = 0;
                    while (!occupied.Add(slot))
                    {
                        slot++;
                    }
                    value.Slot = slot;
                    plan.Width = Math.Max(plan.Width, slot + 1);
                }
            }

            foreach (var value in plan.Values.Where(v => v.Slot >= 0))
            {
                value.Slot = plan.Width - 1 - value.Slot;
            }

            for (int i = 0; i < plan.Stages.Count; i++)
            {
                var stage = plan.Stages[i];
                var args = stage.Arguments;
                bool save = stage.Incoming is { Slot: >= 0 };
                if (stage.Call is null)
                {
                    if (stage.Children.Count > 0 || args.Any(a => a.Value is { Slot: < 0 } v && v != stage.Incoming))
                    {
                        return false;
                    }
                    continue;
                }

                if (plan.Forks.TryGetValue(i, out var fork))
                {
                    if (i == 0 || stage.Children.Count != 0 || stage.Incoming!.Last >= i || fork.Selector.Slot < 0
                        || fork.Captures.Values.Any(value => value.Slot < 0)
                        || !StableList(fork.First) || !StableList(fork.Second))
                    {
                        return false;
                    }
                    continue;
                }

                if (stage.Children.Count > 0)
                {
                    if (stage.Incoming!.Last >= i || args.Any(a => a.Fields is not null))
                    {
                        return false;
                    }
                    foreach (var child in stage.Children)
                    {
                        if (child.Slot >= 0)
                        {
                            if (plan.Values.Any(v => v.Slot == child.Slot && v.Last == i))
                            {
                                return false;
                            }
                        }
                        else
                        {
                            child.Register = Array.FindIndex(args, arg => arg.Value == child);
                            if (child.Register <= 0 || args.Count(arg => arg.Value == child) != 1)
                            {
                                return false;
                            }
                        }
                    }
                }

                var constructed = args.Where(a => a.Fields is not null).ToArray();
                if (constructed.Length > 1 || constructed.Length > 0 && (save || !ValidList(constructed[0])))
                {
                    return false;
                }
                if (i == 0 || constructed.Length > 0)
                {
                    int destination = Array.FindIndex(args, a => a.Fields is not null);
                    var x = new HashSet<int>();
                    for (int j = 0; j < args.Length; j++)
                    {
                        if (args[j].Value is { } v && (i == 0 || v.Slot < 0))
                        {
                            if (v.Register != j || !x.Add(v.Register))
                            {
                                return false;
                            }
                        }
                    }
                    if (destination >= 0)
                    {
                        foreach (var item in constructed[0].Fields!)
                        {
                            foreach (var part in item.Fields!)
                            {
                                if (part.Value is { } v && (i == 0 || v.Slot < 0)
                                    && (v.Register >= destination || !x.Add(v.Register)))
                                {
                                    return false;
                                }
                            }
                        }
                    }
                }

                if (save)
                {
                    int slot = stage.Incoming!.Slot;
                    int old = Array.FindIndex(args, arg => arg.Value?.Slot == slot && arg.Value != stage.Incoming);
                    if (old == 0 && args.Length != 1
                        || args.Count(arg => arg.Value?.Slot == slot && arg.Value != stage.Incoming) > 1)
                    {
                        return false;
                    }
                }
            }

            return true;

            static bool ValidList(LinearOperand arg) =>
                arg is { Fields.Length: > 0, Tail: not null }
                && arg.Fields.All(item => item is { Fields: { } tuple, Tail: null }
                    && tuple.All(part => part.Value is not null || part.Literal is not null));

            static bool StableList(LinearOperand arg) =>
                ValidList(arg) && arg.Fields!.All(item => item.Fields!.All(part => part.Value is not { Slot: < 0 }));
        }
    }
}
