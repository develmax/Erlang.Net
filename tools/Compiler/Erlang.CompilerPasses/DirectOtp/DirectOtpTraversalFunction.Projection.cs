using P = Erlang.Compiler.Passes.PassPrimitives;
using N = DirectOtpNames;
using T = DirectOtpTraversalNames;
using K = DirectOtpCompilerNames;
using S = DirectOtpServiceNames;
using static DirectOtpClause;

internal sealed partial class DirectOtpTraversalFunction
{
    // Separate clauses number their generated labels in reverse order.
    // Expressions in a single clause keep the lexical order.
    private string ProjectionIdentity()
    {
        static int Count(object node)
        {
            if (node is object[] row)
            {
                if (row is [T.Lambda, _, _])
                    return 0;
                if (row is [T.Comprehension or DirectOtpLibraryNames.Comprehension, _, _, _])
                    return 1;

                return row.Sum(Count);
            }

            return node is P.Link list ? P.Each(list).Sum(Count) : 0;
        }

        int index = sequence++;
        if (graph.Module == DirectOtpCallTypeNames.Module)
            return DirectOtpCallTypeNames.Projection(name, arity, index) ?? throw Unsupported(clauses);
        int label = index;
        if (graph.Compiler && !graph.Data)
        {
            var counts = clauses.Select(Count).Where(count => count != 0).ToArray();
            if (counts.Length > 1)
            {
                if (counts.Any(count => count != 1) || index >= counts.Length)
                    throw Unsupported(clauses);
                label = counts.Length - 1 - index;
            }
        }

        return "-" + DirectOtpEmitter.Mfa(name, arity) + S.Comprehension + Number(index) + K.ProjectionMiddle + Number(label) + "-";
    }

    private DirectOtpValue ProjectList(object[] expression, object[]? suffix = null)
    {
        if (iteration is not null || expression is not [T.Comprehension, var position, object[] body, var qualifiers]
            || P.Each(qualifiers).ToArray() is not [object[] generator, .. var filters]
            || generator is not [T.Generator or K.StrictGenerator, _, object[] pattern, object[] entries]
            || graph.Folded(name, arity) && !(graph.Module == DirectOtpCallTypeNames.Module && name == DirectOtpCallTypeNames.Zip && arity == 1))
            throw Unsupported(expression);
        var outer = variables;
        if (DirectOtpTraversalGraph.Variables(pattern).Any(outer.ContainsKey))
            throw Unsupported(pattern);
        int free = DirectOtpTraversalGraph.Variables(body)
            .Concat(filters.SelectMany(DirectOtpTraversalGraph.Variables))
            .Where(outer.ContainsKey).Distinct(StringComparer.Ordinal).Count();
        if (graph.Module == DirectOtpCallTypeNames.Module
            && !CallTypeProjection(
                body,
                generator,
                free,
                filters.Length
            ))
            throw Unsupported(expression);
        var input = Store(Value(entries));
        // In [F(N) ++ X || X <- L] ++ G(N) the release evaluates
        // G(N) once and passes its result into the generated helper.
        // The generator supplies both the caller site and its error line.
        DirectOtpValue? tail = null;
        if (suffix is not null)
        {
            if (entries is not [N.Variable, _, _] || generator[0] is not T.Generator || filters.Length != 0
                || pattern is not [N.Variable, _, string item] || item == N.Ignored
                || body is not [T.Operator, _, T.Append, object[] value, object[] rest]
                || rest is not [N.Variable, _, string after] || item != after
                || !UnaryLocal(value, true, out string source) || !UnaryLocal(suffix, false, out string final)
                || source != final || !outer.ContainsKey(source))
                throw Unsupported(expression);
            tail = Store(Value(suffix));
            free++;
            position = generator[1];
        }
        var result = Fresh();
        code.Line("var " + result + " = new List<Term>();");
        int line = SourceLine(position);
        int callerLine = line;
        if (graph.Compiler && !graph.Data && generator[0] is K.StrictGenerator && filters.Length == 0)
            AssemblerProjection(
                body,
                generator,
                ref free,
                ref callerLine
            );
        string generated = ProjectionIdentity();
        string cell = Fresh();
        calls.Add(T.ErrorCall);
        code.Line("using (" + Frame(callerLine) + ".Enter(context))");
        code.Begin();
        iteration = (emitter.Atom(generated), free + 1);
        code.Line("while (" + input.Code + " is not Nil)");
        code.Begin();
        code.Line("await context.ChargeAsync(1);");
        code.Line("using var " + Fresh() + " = " + result + ".Count == 0 ? null : " + Frame(callerLine) + ".Enter(context);");
        code.Line("if (" + input.Code + " is not Cons " + cell + ")");
        code.Begin();
        code.Line("throw " + Frame(line) + ".Error(context, Term.Tuple(Term.A(ErlangErrorReasons.BadGenerator), " + input.Code + "));");
        code.End();
        code.Line(input.Code + " = " + cell + ".Tail;");
        variables = new Dictionary<string, DirectOtpValue>(outer, StringComparer.Ordinal);
        var tests = new List<string>();
        var matcher = new DirectOtpPattern(
            emitter,
            variables,
            tests,
            Fresh,
            true,
            true,
            true
        );
        matcher.Pattern(pattern, cell + ".Head");
        if (tests.Count != 0)
        {
            code.Line("if (!(" + code.JoinConditions(tests, "&&") + "))");
            code.Begin();
            if (generator[0] is K.StrictGenerator)
                code.Line("throw " + Frame(line) + ".Error(context, Term.Tuple(Term.A(ErlangErrorReasons.BadMatch), " + cell + ".Head));");
            else
                code.Line("continue;");
            code.End();
        }
        foreach (var filter in filters)
        {
            if (MapMembershipFilter(filter))
                continue;
            var selected = Store(Value(filter));
            code.Line("if (" + selected.Code + " is Atom { Name: ErlangBooleanAtoms.False })");
            code.Line("    continue;");
            code.Line("if (" + selected.Code + " is not Atom { Name: ErlangBooleanAtoms.True })");
            code.Begin();
            code.Line("throw " + Frame(line) + ".Error(context, Term.Tuple(Term.A(ErlangErrorReasons.BadFilter), " + selected.Code + "));");
            code.End();
        }
        code.Line(result + ".Add(" + code.Render(Value(body)) + ");");
        variables = outer;
        iteration = null;
        code.End();
        code.End();

        return tail is null
            ? new("Cons.From(" + result + ")")
            : new("Cons.From", new DirectOtpValue(result), tail);
    }

    private static bool UnaryLocal(object[] node, bool increment, out string variable)
    {
        if (node is [N.Call, _, object[] target, var arguments] && target is [N.Literal, _, _]
            && P.Each(arguments).ToArray() is [object[] value])
        {
            if (increment && value is [T.Operator, _, S.Add, object[] left, object[] right]
                && right is [N.Integer, _, 1L])
                value = left;
            if (value is [N.Variable, _, string name])
            {
                variable = name;

                return true;
            }
        }
        variable = string.Empty;

        return false;
    }
}
