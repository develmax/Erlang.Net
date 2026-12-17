namespace Erlang.Compiler;

// Keep untouched source expressions (and their compiler-specific semantics)
// by identity. Decode only a transformed expression whose shape we support.
internal static class BeamLiteralFormTransform
{
    internal static IReadOnlyList<FunctionDefinition> Import(
        ModuleDefinition module,
        Term input,
        Term output,
        IReadOnlyDictionary<Term, Expr> expressionForms
    )
    {
        Term[] before = Cons.Items(input).ToArray();
        Term[] after = Cons.Items(output).ToArray();
        if (before.Length != after.Length)
        {
            throw Unsupported();
        }

        var replacements = new Dictionary<Expr, Expr>(ReferenceEqualityComparer.Instance);
        for (int i = 0; i < before.Length; i++)
        {
            if (before[i].Equals(after[i]))
            {
                continue;
            }

            if (before[i] is not TupleTerm { Items: [Atom { Name: "function" }, ..] })
            {
                throw Unsupported();
            }

            Compare(before[i], after[i]);
        }

        var applied = new HashSet<Expr>(ReferenceEqualityComparer.Instance);
        var functions = module.DeclaredFunctions.Select(function => function with
        {
            Clauses = function.Clauses.Select(clause => clause with
            {
                Guard = clause.Guard is null ? null : Rewrite(clause.Guard),
                Body = Rewrite(clause.Body)
            }).ToArray()
        }).ToArray();
        if (applied.Count != replacements.Count)
        {
            throw Unsupported();
        }

        return functions;

        Expr Rewrite(Expr expression) => BeamTargetedInlining.Rewrite(
            expression,
            unchanged => unchanged,
            rewriteComprehensions: true,
            rewriteScope: node =>
            {
                if (!replacements.TryGetValue(node, out var replacement))
                {
                    return null;
                }

                applied.Add(node);

                return replacement;
            }
        );

        void Compare(Term old, Term changed)
        {
            if (old.Equals(changed))
            {
                return;
            }

            if (old is Cons && changed is Cons)
            {
                var left = Cons.Items(old).ToArray();
                var right = Cons.Items(changed).ToArray();
                if (left.Length != right.Length)
                {
                    throw Unsupported();
                }

                for (int i = 0; i < left.Length; i++)
                {
                    Compare(left[i], right[i]);
                }

                return;
            }

            if (expressionForms.TryGetValue(old, out var expression)
                && TryImport(
                    old,
                    changed,
                    expression,
                    expressionForms,
                    out var converted
                ))
            {
                if (!replacements.TryAdd(expression, converted))
                {
                    throw Unsupported();
                }

                return;
            }

            if (old is not TupleTerm a || changed is not TupleTerm b
                || a.Items.Count != b.Items.Count || a.Items.Count == 0
                || !a.Items[0].Equals(b.Items[0]))
            {
                throw Unsupported($"form {FormKind(old)} -> {FormKind(changed)}; mapped={expressionForms.ContainsKey(old)}");
            }

            int first = a.Items[0] is Atom tag && HasAnnotation(tag.Name)
                && a.Items.Count >= 2 && CanPreserveLocation(tag.Name, a.Items[1], b.Items[1]) ? 2 : 1;
            if (first == 1 && a.Items[0] is Atom marker && HasAnnotation(marker.Name))
            {
                throw Unsupported($"source location for {marker.Name}: {a.Items[1]} -> {b.Items[1]}");
            }

            for (int i = first; i < a.Items.Count; i++)
            {
                Compare(a.Items[i], b.Items[i]);
            }
        }
    }

    private static bool TryImport(
        Term old,
        Term changed,
        Expr expression,
        IReadOnlyDictionary<Term, Expr> forms,
        out Expr replacement
    )
    {
        replacement = expression;
        if (old is not TupleTerm { Items: [Atom tag, var oldAnno, ..] }
            || changed is not TupleTerm { Items: [Atom changedTag, var newAnno, ..] })
        {
            return false;
        }

        if (tag.Name == "integer" && changedTag.Name == "integer"
            && old is TupleTerm { Items: [_, _, Integer previous] }
            && changed is TupleTerm { Items: [_, _, Integer integer] }
            && expression is Expr.Literal literal && literal.Value.Equals(previous)
            && previous.Value != integer.Value && SameLocation(oldAnno, newAnno))
        {
            replacement = literal with { Value = integer };

            return true;
        }

        if (expression is not Expr.Call { DynamicRemote: false } call
            || old is not TupleTerm { Items: [Atom { Name: "call" }, _, _, var oldArgs] })
        {
            return false;
        }

        if (changedTag.Name is "tuple" or "cons" or "nil" or "atom" or "integer")
        {
            return ReadConstant(changed, out replacement);
        }

        if (changed is not TupleTerm
            {
                Items: [Atom { Name: "call" }, _, TupleTerm
                {
                    Items: [Atom { Name: "remote" }, _, TupleTerm { Items: [Atom { Name: "atom" }, _, Atom module] },
                TupleTerm { Items: [Atom { Name: "atom" }, _, Atom function] }]
                }, var changedArgs]
            }
            || module.Name != call.Module || !TryReadLine(newAnno, out int newLine))
        {
            return false;
        }

        var originalArguments = Cons.Items(oldArgs).ToArray();
        var imported = new List<Expr>();
        foreach (Term argument in Cons.Items(changedArgs))
        {
            if (ReadConstant(argument, out var constant))
            {
                imported.Add(constant);
                continue;
            }

            var equivalent = originalArguments.Where(candidate => SameAnnotatedForm(candidate, argument)).ToArray();
            if (equivalent.Length != 1 || !forms.TryGetValue(equivalent[0], out var retained))
            {
                return false;
            }

            imported.Add(retained);
        }

        replacement = new Expr.Call(module.Name, function.Name, imported)
        {
            SourceLine = newLine,
            PreprocessorFile = newLine == 0 ? null : call.PreprocessorFile,
            HasExplicitEmptySourceLocation = newLine == 0
        };

        return true;
    }

    private static bool ReadConstant(Term form, out Expr expression)
    {
        switch (form)
        {
            case TupleTerm { Items: [Atom { Name: "atom" }, _, Atom value] }:
                expression = new Expr.Literal(value);

                return true;
            case TupleTerm { Items: [Atom { Name: "integer" }, _, Integer value] }:
                expression = new Expr.Literal(value);

                return true;
            case TupleTerm { Items: [Atom { Name: "nil" }, _] }:
                expression = new Expr.List([]);

                return true;
            case TupleTerm { Items: [Atom { Name: "tuple" }, _, var elements] }:
                var items = new List<Expr>();
                foreach (Term element in Cons.Items(elements))
                {
                    if (!ReadConstant(element, out var item))
                    {
                        expression = null!;

                        return false;
                    }

                    items.Add(item);
                }

                expression = new Expr.Tuple(items);

                return true;
            case TupleTerm { Items: [Atom { Name: "cons" }, _, var head, var tail] }
                when ReadConstant(head, out var first) && ReadConstant(tail, out var rest):
                expression = rest is Expr.List list
                    ? new Expr.List([first, .. list.Items], list.Tail)
                    : new Expr.List([first], rest);

                return true;
            default:
                expression = null!;

                return false;
        }
    }

    private static bool SameAnnotatedForm(Term left, Term right)
    {
        if (left.Equals(right))
        {
            return true;
        }

        if (left is Cons a && right is Cons b)
        {
            return SameAnnotatedForm(a.Head, b.Head) && SameAnnotatedForm(a.Tail, b.Tail);
        }

        if (left is not TupleTerm x || right is not TupleTerm y || x.Items.Count != y.Items.Count
            || x.Items.Count < 2 || x.Items[0] is not Atom tag || !tag.Equals(y.Items[0]))
        {
            return false;
        }

        int offset = HasAnnotation(tag.Name) && CanPreserveLocation(tag.Name, x.Items[1], y.Items[1]) ? 2 : 1;
        for (int i = offset; i < x.Items.Count; i++)
        {
            if (!SameAnnotatedForm(x.Items[i], y.Items[i]))
            {
                return false;
            }
        }

        return true;
    }

    // Neither a nil expression nor a variable use carries an executable
    // source location in the direct AST. Their updated annotations still
    // flow through the transformed abstract/debug forms.
    private static bool CanPreserveLocation(string tag, Term left, Term right) =>
        SameLocation(left, right) || tag is "nil" or "var";

    private static bool TryReadLine(Term annotation, out int line)
    {
        Term location = Location(annotation);
        if (location is TupleTerm { Items: [Integer first, Integer] })
        {
            location = first;
        }

        if (location is Integer value && value.Value >= 0 && value.Value <= int.MaxValue)
        {
            line = (int)value.Value;

            return true;
        }

        line = 0;

        return false;
    }

    private static bool SameLocation(Term left, Term right) =>
        Location(left).Equals(Location(right));

    private static Term Location(Term term)
    {
        if (term is not Cons)
        {
            return term;
        }

        return Cons.Items(term).OfType<TupleTerm>().SingleOrDefault(pair =>
            pair.Items is [Atom { Name: "location" }, _]) is { } item ? item.Items[1] : term;
    }

    private static bool HasAnnotation(string tag) => tag is "function" or "clause" or "call" or "remote"
        or "atom" or "integer" or "float" or "char" or "string" or "var" or "nil" or "cons" or "tuple"
        or "op" or "fun" or "case" or "if" or "try" or "match" or "block" or "catch" or "receive"
        or "bin" or "bin_element" or "lc" or "bc" or "mc" or "generate" or "b_generate"
        or "map" or "map_field_assoc" or "map_field_exact" or "record" or "record_field" or "record_index";

    private static string FormKind(Term value) => value is TupleTerm { Items: [Atom tag, ..] } ? tag.Name : value.GetType().Name;

    private static NotSupportedException Unsupported(string? detail = null) =>
        new("The direct BEAM importer encountered an unsupported annotation-preserving form change."
            + (detail is null ? string.Empty : " " + detail));
}
