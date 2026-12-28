using System.Globalization;
using P = Erlang.Compiler.Passes.PassPrimitives;
using N = DirectOtpNames;
using T = DirectOtpTraversalNames;
using R = DirectOtpServerNames;
using static DirectOtpClause;

internal sealed partial class DirectOtpTraversalFunction
{
    private readonly DirectOtpEmitter emitter;
    private readonly DirectOtpTraversalGraph graph;
    private readonly DirectOtpCode code;
    private readonly string name;
    private readonly string operation;
    private readonly int arity;
    private readonly int line;
    private readonly object[] clauses;
    private readonly SortedSet<string> calls = new(StringComparer.Ordinal);
    private readonly SortedSet<string> callbacks = new(StringComparer.Ordinal);
    private readonly SortedSet<string> imports = new(StringComparer.Ordinal);
    private Dictionary<string, DirectOtpValue> variables = new(StringComparer.Ordinal);
    private int temporary;
    private bool comprehension;

    internal DirectOtpTraversalFunction(
        DirectOtpEmitter emitter,
        DirectOtpTraversalGraph graph,
        DirectOtpCode code,
        object[] function
    )
    {
        this.emitter = emitter;
        this.graph = graph;
        this.code = code;
        name = (string)function[2];
        operation = emitter.Atom(name);
        arity = checked((int)(long)function[3]);
        line = SourceLine(function[1]);
        clauses = P.Each(function[4]).ToArray();
    }

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    private string Fresh() => "item" + Number(temporary++);

    private string FrameOperation => iteration?.Operation ?? (graph.Folded(name, arity) ? "caller" : operation);
    private string FrameArity => iteration is null && graph.Folded(name, arity) ? "callerArity" : Number(iteration?.Arity ?? arity);

    private string Frame(int at) => code.Render(FrameValue(at));

    private DirectOtpValue FrameValue(int at)
    {
        List<DirectOtpValue> fields = [new("Module"), new(FrameOperation), new(FrameArity), new(Number(at))];
        if (graph.RelativeLocation)
            fields.Add(new("A.Source_" + graph.Module));

        return new DirectOtpValue("new CollectionFrame", fields.ToArray());
    }

    private bool Same(string target, int size) => name == target && arity == size;

    private bool SelfTail(object node)
    {
        if (node is not object[] fields)
            throw Unsupported(node);

        return fields switch
        {
            [N.Call, _, object[] callee, var args] when callee is [N.Literal, _, string local] => Same(local, P.Each(args).Count()),
            [N.Case, _, _, var branches] => P.Each(branches).Any(SelfTail),
            [DirectOtpUtilityNames.Receive, _, var branches] when graph.Module == DirectOtpUtilityNames.NameServer
                => P.Each(branches).Any(SelfTail),
            [DirectOtpServiceNames.If, _, var branches] when graph.Library => P.Each(branches).Any(SelfTail),
            [T.Operator, _, R.OrElse or DirectOtpControlNames.AndAlso, _, var right] when graph.Library => SelfTail(right),
            [N.Clause, _, _, _, var body] => SelfTail(P.Each(body).Last()),
            _ => false
        };
    }

    internal DirectOtpEmitter.Function Emit()
    {
        if (clauses.Length == 0 || line == 0 && (name != N.Behaviour || arity != 1))
            throw Unsupported(clauses);
        string method = DirectOtpEmitter.Method(name, arity);
        code.Line();
        string signature = "private static async ValueTask<Term> " + method + "(";
        bool inline = graph.Inline(name, arity) && graph.Export(name, arity);
        if (inline)
        {
            code.Line(signature + "ProcessContext context, IReadOnlyList<Term> args)");
            code.Line("    => await " + method + "(context, args, false);");
            code.Line();
            code.Line(signature + "ProcessContext context, IReadOnlyList<Term> args, bool inlined)");
        }
        else if (graph.InlineCallback(name, arity) || graph.Folded(name, arity))
            code.Arguments(signature, ["ProcessContext context", "IReadOnlyList<Term> args", "string caller", "int callerArity"], ")");
        else
            code.Line(signature + "ProcessContext context, IReadOnlyList<Term> args)");
        code.Begin();
        code.Line("using var tail = context.EnterSourceTailCall(Module, " + operation + ");");
        bool loop = clauses.Any(SelfTail);
        if (loop)
        {
            code.Line("while (true)");
            code.Begin();
        }
        if (graph.Library)
        {
            code.Line("if (!System.Runtime.CompilerServices.RuntimeHelpers.TryEnsureSufficientExecutionStack())");
            code.Line("    await context.YieldExecution();");
        }
        code.Line("await context.ChargeAsync(1);");
        var arguments = Enumerable.Range(0, arity).Select(i => "args[" + Number(i) + "]").ToArray();
        bool exhaustive = Clauses(clauses, arguments, null);
        var failure = graph.FailureEntry(name, exhaustive);
        if (!exhaustive)
        {
            string failed = operation;
            string values = "args";
            if (graph.Folded(name, arity))
                failed = emitter.Atom(DirectOtpServiceNames.InlinePrefix + DirectOtpEmitter.Mfa(name, arity) + "-");
            if (failure is not null)
            {
                failed = emitter.Atom(failure.ClauseName!);
                values = "[" + string.Join(", ", arguments.Take(arity - failure.Free)) + "]";
            }
            if (inline)
            {
                string alias = DirectOtpServiceNames.InlinePrefix + DirectOtpEmitter.Mfa(name, arity) + "-";
                failed = "inlined ? " + emitter.Atom(alias) + " : " + operation;
            }
            code.Arguments(
                "throw DirectOtpFailure.Clause(",
                ["context", "Module", failed, values, Number(line), line == 0 ? "null" : "A.Source_" + graph.Module],
                ");"
            );
        }
        if (loop)
            code.End();
        code.End();

        WriteContinuations();

        return new DirectOtpEmitter.Function(
            DirectOtpEmitter.Mfa(name, arity),
            method,
            line,
            clauses.Length,
            calls.ToArray(),
            imports.ToArray(),
            !exhaustive,
            callbacks.Count == 0 ? null : callbacks.ToArray()
        );
    }

    private bool Clauses(object[] entries, string[] values, string? result)
    {
        var parent = variables;
        bool first = true;
        bool exhaustive = false;
        foreach (object entry in entries)
        {
            if (exhaustive || entry is not object[] row || row is not [N.Clause, _, var patterns, var guards, var body])
                throw Unsupported(entry);
            object[] heads = P.Each(patterns).ToArray();
            if (heads.Length != values.Length)
                throw Unsupported(entry);
            variables = new Dictionary<string, DirectOtpValue>(parent, StringComparer.Ordinal);
            var conditions = new List<string>();
            var matcher = new DirectOtpPattern(
                emitter,
                variables,
                conditions,
                Fresh,
                true,
                true,
                graph.Library,
                graph.Compiler ? code : null,
                graph.Compiler && !graph.Data
            );
            for (int i = 0; i < heads.Length; i++)
                matcher.Pattern(heads[i], values[i]);
            AddGuards(conditions, guards);
            exhaustive = conditions.Count == 0;
            if (!exhaustive)
                code.Line((first ? "if (" : "else if (") + code.JoinConditions(conditions, "&&") + ")");
            else if (!first)
                code.Line("else");
            if (!exhaustive || !first)
                code.Begin();
            var scoped = localLambdas;
            if (graph.Library)
                localLambdas = new Dictionary<string, object[]>(scoped, StringComparer.Ordinal);
            Statements(P.Each(body).ToArray(), result);
            localLambdas = scoped;
            if (!exhaustive || !first)
                code.End();
            first = false;
        }
        variables = parent;

        return exhaustive;
    }

    private void AddGuards(List<string> conditions, object guards)
    {
        if (graph.Control)
        {
            if (graph.Service && P.Each(guards).ToArray() is [var only]
                && P.Each(only).ToArray() is [object[] literal] && literal is [N.Literal, _, DirectOtpControlNames.True])
                return;
            var guardsByClause = P.Each(guards).Select(branch =>
                "(" + code.JoinConditions(P.Each(branch).Select(Guard).ToArray(), "&&", 2) + ")").ToArray();
            if (guardsByClause.Length != 0)
                conditions.Add("(" + code.JoinConditions(guardsByClause, "||", 2) + ")");

            return;
        }
        var alternatives = new List<string>();
        foreach (object branch in P.Each(guards))
        {
            if (P.Each(branch).ToArray() is not [object[] test]
                || test is not [T.Operator, _, string op, object[] argument, object[] literal]
                || argument is not [N.Variable, _, string variable] || !variables.TryGetValue(variable, out var binding)
                || literal is not [T.Character or N.Integer, _, long value])
                throw Unsupported(branch);
            switch (op)
            {
                case T.Equal:
                    calls.Add(T.Comparison);
                    alternatives.Add(binding.Code + ".NumericEquals(Term.I(" + Number(value) + "))");
                    break;
                case T.ExactMismatch:
                    calls.Add(T.ExactComparison);
                    alternatives.Add("!" + binding.Code + ".Equals(Term.I(" + Number(value) + "))");
                    break;
                default:
                    throw Unsupported(test);
            }
        }
        if (alternatives.Count != 0)
            conditions.Add("(" + code.JoinConditions(alternatives, "||", 2) + ")");
    }

    private void Statements(object[] body, string? result)
    {
        if (body.Length == 0)
            throw Unsupported(body);
        for (int index = 0; index < body.Length - 1; index++)
        {
            object statement = body[index];
            if (statement is not object[] expression)
                throw Unsupported(statement);
            if (graph.Library && expression is [N.Match, _, _, object[] lambda] && lambda is [T.Lambda, _, _]
                && InlineBody(expression, body[(index + 1)..]))
                continue;
            switch (expression)
            {
                case [N.Match, _, object[] target, var value] when target is [N.Variable, _, string variable]
                    && variable != N.Ignored && !variables.ContainsKey(variable):
                    var local = Store(ReturnValue(
                        value,
                        variable,
                        result,
                        body[(index + 1)..]
                    ));
                    variables.Add(variable, local);
                    break;
                case [T.Operator, _, R.Send, _, _] when graph.Server:
                    Send(expression);
                    break;
                case [N.Literal, _, DirectOtpSharingNames.Skip] when graph.Compiler && !graph.Data:
                case [N.Variable, _, string current] when graph.Compiler && !graph.Data && variables.ContainsKey(current):
                case [N.Literal, _, N.Success] when graph.Service:
                    break;
                case [T.Comprehension, _, _, _] when graph.Service:
                    Iterate(expression, true);
                    break;
                case [N.Match, _, object[] ignored, var right] when graph.Service && ignored is [N.Variable, _, N.Ignored]:
                    code.Line("_ = " + code.Render(Value(right)) + ";");
                    break;
                case [N.Match, var position, object[] target, var value] when graph.Control
                    && (target is [N.Tuple, _, _] || graph.Service && target is [N.List, _, _, _] or [N.Literal, _, _]):
                    Bind(target, value, SourceLine(position));
                    break;
                case [N.Match, _, object[] target, object[] source] when graph.Data
                    && target is [DirectOtpSegmentNames.Binary, _, _] && source is [DirectOtpSegmentNames.Binary, _, _]:
                    BindNibbles(target, source);
                    break;
                case [N.Match, var position, object[] target, var value] when graph.Compiler:
                    Bind(target, value, SourceLine(position));
                    break;
                case [T.Operator, _, R.OrElse or DirectOtpControlNames.AndAlso, _, _] when graph.Compiler:
                    code.Line("_ = " + code.Render(Value(expression)) + ";");
                    break;
                case [DirectOtpServiceNames.If, _, _] when graph.Module == DirectOtpXmlNames.Validate:
                    code.Line("_ = " + code.Render(Value(expression)) + ";");
                    break;
                case [N.Case, _, _, _] when graph.Control:
                    code.Line("_ = " + code.Render(Case(expression, false)) + ";");
                    break;
                case [N.Call, _, _, _]:
                    Invoke(expression, false, true);
                    break;
                default:
                    throw Unsupported(statement);
            }
        }
        var final = body[^1];
        if (graph.Server && final is object[] match && match is [N.Match, var at, object[] literal, var expressionValue]
            && literal is [N.Literal, _, _])
        {
            Bind(literal, expressionValue, SourceLine(at));
            final = literal;
        }
        if (graph.Module == DirectOtpUtilityNames.NameServer && result is null && final is object[] receive
            && receive is [DirectOtpUtilityNames.Receive, _, _])
        {
            ReceiveMessage(receive);

            return;
        }
        if (graph.Module == DirectOtpUtilityNames.Versions && result is not null && final is object[] fail
            && Remote(
                fail,
                N.Erlang,
                N.Error,
                out var reasons2
            ) && reasons2.Length == 2)
        {
            BadArgument(fail);

            return;
        }
        if (result is not null && graph.Module == DirectOtpXmlNames.Validate
            && final is object[] terminal && Remote(
                terminal,
                N.Erlang,
                T.Exit,
                out var reasons
            ) && reasons.Length == 1)
        {
            Invoke(terminal, true, false);

            return;
        }
        if (result is not null)
        {
            code.Line(result + " = " + code.Render(Value(final)) + ";");

            return;
        }
        if (graph.Data && graph.Module == DirectOtpXmlNames.Validate && final is object[] validation
            && validation is [DirectOtpControlNames.Try, _, _, _, _, _])
        {
            XmlValidationTry(validation);

            return;
        }
        if (final is object[] call && call is [N.Call, _, _, _])
        {
            if (graph.Server && call[2] is object[] target && target is [N.Remote, _, object[] module, object[] function]
                && module is [N.Literal, _, N.Erlang] && function is [N.Literal, _, N.Error] && P.Each(call[3]).Count() == 2)
            {
                BadArgument(call);

                return;
            }
            Invoke(call, true, false);

            return;
        }
        if (graph.Library && final is object[] condition && condition is [DirectOtpServiceNames.If, var conditionAt, var alternatives])
        {
            if (!Clauses(P.Each(alternatives).ToArray(), [], null))
                code.Line("throw " + Frame(SourceLine(conditionAt)) + ".Error(context, Term.A(ErlangErrorReasons.IfClause));");

            return;
        }
        if (graph.Library && final is object[] binary && binary is [T.Operator, var site, R.OrElse or DirectOtpControlNames.AndAlso, var left, var finalRight])
        {
            bool orElse = binary[2] is R.OrElse;
            calls.Add(orElse ? R.OrElseCall : DirectOtpControlNames.AndAlsoCall);
            var value = Store(Value(left));
            var check = new DirectOtpValue(
                "DirectOtpControl.Continue",
                new DirectOtpValue("context"),
                FrameValue(SourceLine(site)),
                value
            );
            code.Line("if (" + (orElse ? "" : "!") + code.Render(check) + ")");
            code.Line("    return " + value.Code + ";");
            Statements([finalRight], null);

            return;
        }
        if (graph.Data && final is object[] tail && DataTail(tail))
            return;
        if (final is object[] branch && branch is [N.Case, _, _, _])
        {
            Case(branch, true);

            return;
        }
        var returned = Value(final);
        code.Separate();
        code.Line("return " + code.Render(returned) + ";");
    }
}
