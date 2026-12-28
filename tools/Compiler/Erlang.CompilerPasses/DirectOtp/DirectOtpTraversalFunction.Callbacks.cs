using N = DirectOtpNames;
using T = DirectOtpTraversalNames;
using P = Erlang.Compiler.Passes.PassPrimitives;
using static DirectOtpClause;

internal sealed partial class DirectOtpTraversalFunction
{
    private DirectOtpValue Closure(object[] expression)
    {
        (DirectOtpPlan.Callback site, string[] captures) = expression is [T.Lambda, _, object[] reference]
            && reference is [N.Function, string target, long size] && size is 1 or 2 or 3 && graph.Compiler
                ? (graph.LocalReference(target, (int)size), Array.Empty<string>())
                : graph.LiftLibrary(DirectOtpEmitter.Mfa(name, arity), expression, variables);
        calls.Add(graph.Local(site.Name, site.Arity));

        return Store(new DirectOtpValue(
            "DirectOtpClosure.Create",
            new DirectOtpValue("context"),
            new DirectOtpValue("Module"),
            new DirectOtpValue(emitter.Atom(site.Name)),
            new DirectOtpValue("A.Fingerprint_" + graph.Module),
            new DirectOtpValue("[", captures.Select(variable => variables[variable]).ToArray()),
            new DirectOtpValue(DirectOtpEmitter.Method(site.Name, site.Arity)),
            new DirectOtpValue(Number(site.Index)),
            new DirectOtpValue(Number(site.Arity - site.Free))
        ));
    }

    // A compiler-local lambda may be fully inlined and have no FunT entry
    // when all uses are immediate calls. Require distinct argument names
    // and a single unguarded clause. The lexical frame is restored after use.
    private Dictionary<string, object[]> localLambdas = new(StringComparer.Ordinal);

    private bool InlineBody(object[] bind, object[] remaining)
    {
        if (bind is not [N.Match, _, object[] variable, object[] expression]
            || variable is not [N.Variable, _, string slot] || slot == N.Ignored || variables.ContainsKey(slot)
            || expression is not [T.Lambda, _, object[] body] || body is not [T.Alternatives, var clauses]
            || P.Each(clauses).ToArray() is not [object[] clause] || clause is not [N.Clause, _, var heads, var guards, _]
            || P.Each(guards).Any() || P.Each(heads).Count() != 3)
            return false;
        bool called = false;

        void Validate(object node)
        {
            if (node is object[] row)
            {
                if (row is [N.Call, _, object[] target, var args] && target is [N.Variable, _, string name] && name == slot)
                {
                    if (P.Each(args).Count() != 3)
                        throw Unsupported(node);
                    called = true;
                    Validate(args);

                    return;
                }
                if (row is [N.Variable, _, string used] && used == slot)
                    throw Unsupported(node);
                foreach (var child in row)
                    Validate(child);
            }
            else if (node is P.Link)
            {
                foreach (object child in P.Each(node))
                    Validate(child);
            }
        }

        Validate(remaining);
        if (!called || !localLambdas.TryAdd(slot, clause))
            throw Unsupported(bind);

        return true;
    }

    private DirectOtpValue ApplyInline(object[] clause, DirectOtpValue[] args, bool separateScope = false)
    {
        var outer = variables;
        variables = separateScope
            ? new Dictionary<string, DirectOtpValue>(StringComparer.Ordinal)
            : new Dictionary<string, DirectOtpValue>(outer, StringComparer.Ordinal);
        object[] parameters = P.Each(clause[2]).ToArray();
        if (args.Length != parameters.Length)
            throw Unsupported(clause);
        for (int i = 0; i < parameters.Length; i++)
        {
            if (parameters[i] is not object[] head || head is not [N.Variable, _, string variable] || variable == N.Ignored
                || variables.ContainsKey(variable))
                throw Unsupported(clause);
            variables.Add(variable, Store(args[i]));
        }
        string destination = Fresh();
        code.Line("Term " + destination + ";");
        Statements(P.Each(clause[4]).ToArray(), destination);
        variables = outer;

        return new(destination);
    }
}
