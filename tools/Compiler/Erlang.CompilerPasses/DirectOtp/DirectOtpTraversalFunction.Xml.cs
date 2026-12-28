using P = Erlang.Compiler.Passes.PassPrimitives;
using N = DirectOtpNames;
using T = DirectOtpTraversalNames;
using C = DirectOtpControlNames;
using X = DirectOtpXmlNames;
using static DirectOtpClause;

internal sealed partial class DirectOtpTraversalFunction
{
    private DirectOtpValue XmlInheritance(object[] call, string owner, DirectOtpValue module)
    {
        if (!Same(X.CheckInheritance, 2) || clauses is not [object[] clause]
            || P.Each(clause[2]).ToArray() is not [object[] variable, _] || !Variable(variable, owner)
            || P.Each(clause[3]).Any() || P.Each(clause[4]).ToArray() is not [object[] choice]
            || choice is not [N.Case, _, var candidate, _] || !ReferenceEquals(candidate, call))
            throw Unsupported(call);

        string entry = graph.External(N.Erlang, X.Apply, 3);
        calls.Add(entry);
        imports.Add(entry);
        callbacks.Add(owner + ":" + DirectOtpEmitter.Mfa(X.Inherit, 0));

        return new DirectOtpValue(
            "context.Runtime.Modules.Call",
            new DirectOtpValue("context"),
            new DirectOtpValue(emitter.Atom(N.Erlang)),
            new DirectOtpValue(emitter.Atom(X.Apply)),
            new DirectOtpValue(
                "[",
                module,
                new DirectOtpValue("Term.A(" + emitter.Atom(X.Inherit) + ")"),
                new DirectOtpValue("Nil.Value")
            )
        );
    }

    private void CheckXmlApplication(
        object[] call,
        string key,
        object[] arguments,
        bool tail
    )
    {
        if (key == DirectOtpCompilerNames.HeadCall)
        {
            if (!XmlVisitedHead(call, arguments))
                throw Unsupported(call);

            return;
        }
        if (key is not (DirectOtpSsaNames.Apply or X.ExportedCall))
            return;
        if (!Same(X.Dispatch, X.DispatchArity) || clauses is not [object[] clause, object[] stop, object[] retry]
            || !XmlDispatchEnd(stop, retry)
            || P.Each(clause[2]).ToArray() is not [object[] providers, object[] tag, _, object[] supplied, object[] size, _]
            || providers is not [N.List, _, object[] first, _] || first is not [N.Variable, _, string owner]
            || tag is not [N.Variable, _, string target] || supplied is not [N.Variable, _, string args]
            || size is not [N.Variable, _, string count] || P.Each(clause[3]).Any()
            || P.Each(clause[4]).ToArray() is not [object[] choice]
            || choice is not [N.Case, _, object[] test, var branches]
            || !Remote(
                test,
                N.Erlang,
                X.Exported,
                out var checkedArguments
            )
            || checkedArguments is not [object[] m, object[] f, object[] arity]
            || !Variable(m, owner) || !Variable(f, target) || !Variable(arity, count)
            || P.Each(branches).ToArray() is not [object[] yes, object[] no]
            || !Branch(yes, C.True, out var handler) || !Branch(no, C.False, out _)
            || !Remote(
                handler,
                N.Erlang,
                X.Apply,
                out var applied
            )
            || applied is not [object[] module, object[] operation, object[] list]
            || !Variable(module, owner) || !Variable(operation, target) || !Variable(list, args)
            || (key == X.ExportedCall ? tail || !ReferenceEquals(call, test) : !tail || !ReferenceEquals(call, handler)))
            throw Unsupported(call);

        if (key == DirectOtpSsaNames.Apply)
            foreach (int length in X.ArgumentCounts)
                callbacks.Add(owner + ":" + DirectOtpEmitter.Mfa(target, length));
    }

    // The release eliminates hd/1 after a successful membership test.
    private bool XmlVisitedHead(object[] call, object[] arguments)
        => Same(X.CallbackList, 2) && clauses is [object[] clause, _]
            && P.Each(clause[2]).ToArray() is [_, object[] visited]
            && visited is [N.Variable, _, string list]
            && P.Each(clause[4]).ToArray() is [object[] choice]
            && choice is [N.Case, _, object[] member, var branches]
            && Remote(
                member,
                T.Lists,
                X.Member,
                out var inputs
            )
            && inputs is [_, object[] path] && Variable(path, list)
            && P.Each(branches).ToArray() is [_, object[] hit]
            && Branch(hit, C.True, out var error) && Remote(
                error,
                N.Erlang,
                T.Exit,
                out var reasons
            )
            && reasons is [object[] reason] && reason is [N.Tuple, _, var fields]
            && P.Each(fields).ToArray() is [_, object[] tuple] && tuple is [N.Tuple, _, var values]
            && P.Each(values).ToArray() is [_, var candidate] && ReferenceEquals(candidate, call)
            && arguments is [object[] examined] && Variable(examined, list);
}
