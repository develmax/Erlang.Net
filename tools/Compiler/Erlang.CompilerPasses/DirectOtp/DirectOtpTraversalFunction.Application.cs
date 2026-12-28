using P = Erlang.Compiler.Passes.PassPrimitives;
using N = DirectOtpNames;
using C = DirectOtpControlNames;
using A = DirectOtpSsaNames;
using static DirectOtpClause;

internal sealed partial class DirectOtpTraversalFunction
{
    // Only the literal evaluator may dispatch a built-in named by a term.
    // Its source must guard this exact call with is_pure and the length of
    // the same list. Runtime dispatch remains in the selected erlang owner.
    private void MarkPureApplication(object[] call, object[] arguments)
    {
        if (graph.Module != A.Module || !Same(A.Evaluate, 1)
            || arguments is not [object[] module, object[] selected, object[] list]
            || module is not [N.Literal, _, N.Erlang] || selected is not [N.Variable, _, string bif]
            || list is not [N.Variable, _, string items] || clauses is not [object[] clause, object[] other]
            || !Wildcard(other) || P.Each(other[4]).ToArray() is not [object[] skip] || skip is not [N.Literal, _, A.Any]
            || P.Each(clause[4]).ToArray() is not [object[] match, object[] choose]
            || match is not [N.Match, _, object[] binder, object[] literals] || !Variable(binder, items)
            || !LiteralSource(clause, literals, bif) || choose is not [N.Case, _, object[] chosen, var branches]
            || !Variable(chosen, items) || P.Each(branches).ToArray() is not [object[] none, object[] some]
            || !Branch(none, A.None, out var fallback) || fallback is not [N.Literal, _, A.Any]
            || !Wildcard(some) || P.Each(some[4]).ToArray() is not [object[] measure, object[] guard]
            || measure is not [N.Match, _, object[] count, object[] length] || count is not [N.Variable, _, string size]
            || !Remote(
                length,
                N.Erlang,
                A.Length,
                out var inputs
            )
            || inputs is not [object[] input] || !Variable(input, items)
            || !PureBranch(
                guard,
                call,
                bif,
                size
            ))
            throw Unsupported(call);
        for (int i = 1; i <= A.MaximumLiteralArguments; i++)
            callbacks.Add(N.Erlang + ":" + DirectOtpEmitter.Mfa(bif, i));
    }

    private static bool Variable(object[] value, string variable)
        => value is [N.Variable, _, string name] && name == variable;

    private static bool Branch(object[] branch, string atom, out object[] expression)
    {
        expression = [];
        if (branch is not [N.Clause, _, var patterns, var guards, var body] || P.Each(guards).Any()
            || P.Each(patterns).ToArray() is not [object[] pattern] || pattern is not [N.Literal, _, string value]
            || value != atom || P.Each(body).ToArray() is not [object[] result])
            return false;
        expression = result;

        return true;
    }

    private static bool Remote(
        object[] expression,
        string module,
        string method,
        out object[] arguments
    )
    {
        arguments = [];
        if (expression is not [N.Call, _, object[] callee, var args]
            || callee is not [N.Remote, _, object[] owner, object[] target]
            || owner is not [N.Literal, _, string name] || name != module
            || target is not [N.Literal, _, string operation] || operation != method)
            return false;
        arguments = P.Each(args).ToArray();

        return true;
    }

    private static bool LiteralSource(object[] clause, object[] expression, string bif)
    {
        if (P.Each(clause[2]).ToArray() is not [object[] pattern] || P.Each(clause[3]).Any()
            || pattern is not [N.Tuple, _, var fields]
            || P.Each(fields).ToArray() is not [object[] tag, _, _, object[] operatorField, object[] argumentField]
            || tag is not [N.Literal, _, A.Instruction] || operatorField is not [N.Tuple, _, var details]
            || P.Each(details).ToArray() is not [object[] op, object[] function]
            || op is not [N.Literal, _, A.Bif] || !Variable(function, bif)
            || argumentField is not [N.Variable, _, string source] || source == N.Ignored
            || expression is not [N.Case, _, object[] input, var alternatives] || !Variable(input, source)
            || P.Each(alternatives).ToArray() is not [.. var branches, object[] other]
            || branches.Length != A.MaximumLiteralArguments || !Wildcard(other)
            || P.Each(other[4]).ToArray() is not [object[] fallback] || fallback is not [N.Literal, _, A.None])
            return false;
        for (int i = 0; i < branches.Length; i++)
        {
            if (branches[i] is not object[] branch || P.Each(branch[3]).Any()
                || P.Each(branch[2]).ToArray() is not [object[] literals]
                || P.Each(branch[4]).ToArray() is not [object[] values])
                return false;
            var used = new HashSet<string>(StringComparer.Ordinal);
            for (int j = 0; j <= i; j++)
            {
                if (literals is not [N.List, _, object[] pair, object[] next] || pair is not [N.Tuple, _, var members]
                    || P.Each(members).ToArray() is not [object[] literal, object[] field]
                    || literal is not [N.Literal, _, A.Literal] || field is not [N.Variable, _, string variable]
                    || variable == N.Ignored || !used.Add(variable)
                    || values is not [N.List, _, object[] value, object[] rest] || !Variable(value, variable))
                    return false;
                literals = next;
                values = rest;
            }
            if (literals is not [N.EmptyList, _] || values is not [N.EmptyList, _])
                return false;
        }

        return true;
    }

    private static bool Wildcard(object[] clause)
        => clause is [N.Clause, _, var arguments, var guards, _] && !P.Each(guards).Any()
            && P.Each(arguments).ToArray() is [object[] item] && item is [N.Variable, _, N.Ignored];

    private static bool WrappedResult(object results)
        => P.Each(results).ToArray() is [object[] branch]
            && branch is [N.Clause, _, var patterns, var guards, var body] && !P.Each(guards).Any()
            && P.Each(patterns).ToArray() is [object[] result] && result is [N.Variable, _, string variable]
            && P.Each(body).ToArray() is [object[] pair] && pair is [N.Tuple, _, var fields]
            && P.Each(fields).ToArray() is [object[] literal, object[] value]
            && literal is [N.Literal, _, A.Literal] && Variable(value, variable);

    private static bool PureBranch(
        object[] expression,
        object[] call,
        string bif,
        string arity
    )
        => expression is [N.Case, _, object[] pure, var alternatives]
            && Remote(
                pure,
                A.Bifs,
                A.Pure,
                out var arguments
            )
            && arguments is [object[] module, object[] function, object[] size]
            && module is [N.Literal, _, N.Erlang] && Variable(function, bif) && Variable(size, arity)
            && P.Each(alternatives).ToArray() is [object[] yes, object[] no]
            && Branch(no, C.False, out var skip) && skip is [N.Literal, _, A.Any]
            && Branch(yes, C.True, out var handler)
            && handler is [C.Try, _, var attempted, var results, var errors, var after]
            && WrappedResult(results) && !P.Each(after).Any()
            && P.Each(attempted).ToArray() is [object candidate] && ReferenceEquals(candidate, call)
            && P.Each(errors).ToArray() is [object[] clause] && ClassHandler(clause)
            && P.Each(clause[4]).ToArray() is [object[] failed] && failed is [N.Literal, _, A.Failed];
}
