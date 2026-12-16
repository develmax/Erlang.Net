using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ProjectedTailChild(
            int Position,
            int Register,
            EventRecord Record,
            List<(int Position, Term Value)> Tests
        );

        private sealed record ProjectedTailContext(EventRecord Event, EventRecord State, List<ProjectedTailChild> Children);

        private static NestedTailRow? ReadProjectedTailRow(Clause clause)
        {
            if (clause.Patterns is not [Erlang.Pattern.Literal { Value: Atom }, var message, AliasPattern alias]
                || clause.Body is not Expr.Sequence { Items: [_, _, _, _, Expr.Case] }
                || ReadEventRecord(message) is not { Alias: null } envelope
                || !TryReadPatternAlias(alias, out var receiver, out var shape)
                || shape is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..] } tuple
                || ReadNestedTailRow(clause with { Patterns = [clause.Patterns[0], message, receiver] }) is not { } row
                || IsWildcard(receiver))
            {
                return null;
            }

            var children = new List<ProjectedTailChild>();
            var names = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 1; i < tuple.Items.Count; i++)
            {
                var pattern = tuple.Items[i];
                if (pattern is Erlang.Pattern.Variable field)
                {
                    if (!IsWildcard(field))
                    {
                        if (!BindOnce(row.Names, field))
                        {
                            return null;
                        }

                        names.Add(field.Name, i);
                    }

                    continue;
                }

                Erlang.Pattern.Variable? binding = null;
                if (pattern is AliasPattern child)
                {
                    if (!TryReadPatternAlias(child, out var name, out pattern) || !BindOnce(row.Names, name))
                    {
                        return null;
                    }

                    binding = name;
                }

                if (pattern is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom key }, ..] } nested)
                {
                    return null;
                }

                var fields = new Dictionary<string, int>(StringComparer.Ordinal);
                var tests = new List<(int, Term)>();
                for (int index = 1; index < nested.Items.Count; index++)
                {
                    if (nested.Items[index] is Erlang.Pattern.Variable input)
                    {
                        if (IsWildcard(input))
                        {
                            continue;
                        }

                        if (!BindOnce(row.Names, input))
                        {
                            return null;
                        }

                        fields.Add(input.Name, index);
                    }
                    else if (ReadClosedTuplePatternLiteral(nested.Items[index]) is { } known)
                    {
                        tests.Add((index, known));
                    }
                    else
                    {
                        return null;
                    }
                }

                int register = row.Inputs.Length + children.Count;
                if (register + 1 >= FirstReservedXRegister)
                {
                    return null;
                }

                var record = new EventRecord(
                    key,
                    nested.Items.Count,
                    binding,
                    fields
                );
                children.Add(new(
                    i,
                    register,
                    record,
                    tests
                ));
            }

            return row with
            {
                Source = clause,
                Projections = new(envelope, new(
                    tag,
                    tuple.Items.Count,
                    receiver,
                    names
                ), children)
            };
        }

        private sealed record ProjectedTailChoice(
            Atom Success,
            Expr Continue,
            EventRecord Alternative,
            Expr Otherwise,
            Expr.Case Source
        );

        private static ProjectedTailChoice? ReadProjectedTailChoice(Expr.Case choice, HashSet<string> names)
        {
            if (choice.Clauses is not
                [
                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom ok }], Body: var proceed },
                { Guard: null, Patterns: [var alias], Body: var otherwise }
                ] || ReadEventRecord(alias) is not { Alias: { } binding, Fields.Count: 0 } alternative
                || names.Contains(binding.Name))
            {
                return null;
            }

            return new(
                ok,
                proceed,
                alternative,
                otherwise,
                choice
            );
        }

        private sealed record ProjectedTailWrite(
            ProjectedTailChild Child,
            int Index,
            Term? Value
        );

        private sealed record ProjectedTailApply(
            ProjectedTailChild Receiver,
            int MethodField,
            ProjectedTailWrite First,
            ProjectedTailWrite Second,
            Term FirstValue,
            Term SecondValue,
            Atom Method,
            Expr.Call Apply
        );

        private static ProjectedTailApply? ReadProjectedTailApply(
            ProjectedTailContext context,
            Expr body,
            HashSet<string> names,
            Erlang.Pattern.Variable carried
        )
        {
            if (body is not Expr.Sequence
                {
                    Items:
                    [
                        Expr.Match { Pattern: Erlang.Pattern.Variable changed, Value: Expr.RecordUpdate left },
                        Expr.Call
                    {
                        DynamicRemote: true, Module: ErlangModuleNames.Module, Function: AutoImportNames.Apply,
                        Arguments:
                            [
                                Expr.Variable ownerValue,
                                Expr.Literal { Value: Atom method },
                                Expr.List { Tail: null, Items: [var first, var second, Expr.RecordUpdate outer] }
                            ]
                    } apply
                    ]
                } || !DistinctBindings(changed) || names.Contains(changed.Name)
                || left.Fields is not [var a] || !TryFoldSourceConstant(a.Value, out var literal)
                || outer.Fields is not [{ Value: Expr.Variable updated } l, { Value: Expr.RecordUpdate right } r]
                || updated.Name != changed.Name || !IsProjectedUpdate(outer, context.State)
                || outer.Arity >= RecordUpdateArityLimit || l.Index >= r.Index
                || right.Fields is not [{ Value: Expr.Variable source } b] || source.Name != carried.Name
                || context.Children.FirstOrDefault(x => x.Position == l.Index) is not { } lc
                || context.Children.FirstOrDefault(x => x.Position == r.Index) is not { } rc
                || !CanUpdate(left, lc, a.Index) || !CanUpdate(right, rc, b.Index)
                || context.Children.FirstOrDefault(x => x.Record.Fields.ContainsKey(ownerValue.Name)) is not { } provider
                || !TryFoldSourceConstant(first, out var prefix) || !TryFoldSourceConstant(second, out var value))
            {
                return null;
            }

            return new(
                provider,
                provider.Record.Fields[ownerValue.Name],
                new(lc, a.Index, literal),
                new(rc, b.Index, null),
                prefix,
                value,
                method,
                apply
            );

            static bool CanUpdate(Expr.RecordUpdate update, ProjectedTailChild child, int index) =>
                child.Record.Alias is not null && IsProjectedUpdate(update, child.Record)
                    && index > 0 && index < update.Arity && update.Arity < RecordUpdateArityLimit;
        }
    }
}
