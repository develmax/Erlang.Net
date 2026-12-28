using P = Erlang.Compiler.Passes.PassPrimitives;
using N = DirectOtpNames;
using K = DirectOtpCompilerNames;
using static DirectOtpClause;

internal sealed partial class DirectOtpTraversalFunction
{
    private DirectOtpValue Maybe(object[] expression)
    {
        if (expression is not [K.Maybe, _, var body, object[] fallback]
            || fallback is not [K.Else, var position, var alternatives])
            throw Unsupported(expression);
        var scope = variables;
        var steps = P.Each(body).ToArray();
        var clauses = P.Each(alternatives).ToArray();
        if (steps.Length < 2 || clauses.Length == 0)
            throw Unsupported(expression);
        var destination = Fresh();
        code.Line("Term " + destination + ";");
        variables = new Dictionary<string, DirectOtpValue>(scope, StringComparer.Ordinal);
        Next(0);
        variables = scope;

        return new(destination);

        void Next(int index)
        {
            if (index == steps.Length - 1)
            {
                code.Line(destination + " = " + code.Render(Value(steps[index])) + ";");

                return;
            }
            if (steps[index] is not object[] step || step is not [K.MaybeMatch, _, object[] pattern, var value])
                throw Unsupported(steps[index]);
            var subject = Store(Value(value));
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
            matcher.Pattern(pattern, subject.Code);
            if (tests.Count == 0)
                throw Unsupported(pattern);
            code.Line("if (" + code.JoinConditions(tests, "&&") + ")");
            code.Begin();
            Next(index + 1);
            code.End();
            code.Line("else");
            code.Begin();
            variables = scope;
            if (!Clauses(clauses, [subject.Code], destination))
            {
                code.Line("else");
                code.Begin();
                code.Line("throw " + Frame(SourceLine(position)) + ".Error(context, Term.Tuple(Term.A(ErlangErrorReasons.ElseClause), " + subject.Code + "));");
                code.End();
            }
            code.End();
        }
    }
}
