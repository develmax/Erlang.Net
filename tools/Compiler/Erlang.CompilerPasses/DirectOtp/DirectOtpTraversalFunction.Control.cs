using P = Erlang.Compiler.Passes.PassPrimitives;
using N = DirectOtpNames;
using T = DirectOtpTraversalNames;
using C = DirectOtpControlNames;
using S = DirectOtpServiceNames;
using R = DirectOtpServerNames;
using K = DirectOtpCompilerNames;
using static DirectOtpClause;

internal sealed partial class DirectOtpTraversalFunction
{
    private object[]? caughtCall;

    private string Operand(object node)
    {
        if (node is not object[] fields || fields is not ([N.Variable, _, _] or [N.Integer, _, _]))
            throw Unsupported(node);

        return code.Render(Value(node));
    }

    private string Compare(
        string comparison,
        object left,
        object right,
        bool evaluate = false
    )
    {
        (string operationName, string condition) = comparison switch
        {
            C.Greater => (C.GreaterCall, " > 0"),
            S.Less when graph.Service => (S.LessCall, " < 0"),
            C.AtLeast => (C.AtLeastCall, " >= 0"),
            C.AtMost => (C.AtMostCall, " <= 0"),
            _ => throw Unsupported(comparison)
        };
        if (graph.Service && comparison == C.AtMost && left is object[] start && start is [N.Integer, _, _]
            && right is object[] end && end is [N.Variable, _, _])
            graph.ReversedBounds = true;
        calls.Add(operationName);

        if (evaluate && graph.Compiler)
            return code.Render(Value(left)) + ".CompareTo(" + code.Render(Value(right)) + ")" + condition;

        return Operand(left) + ".CompareTo(" + Operand(right) + ")" + condition;
    }

    private string Guard(object test)
    {
        if (test is not object[] row)
            throw Unsupported(test);
        switch (row)
        {
            case [N.Call, _, object[] remote, var arguments] when graph.Compiler
                && remote is [N.Remote, _, object[] owner, object[] function]
                && owner is [N.Literal, _, N.Erlang] && function is [N.Literal, _, DirectOtpCompilerNames.RecordTest]
                && P.Each(arguments).ToArray() is [object[] value, object[] tag, object[] size] && value is [N.Variable, _, _]
                && tag is [N.Literal, _, string record] && size is [N.Integer, _, long count] && count > 0 && count <= int.MaxValue:
                calls.Add(DirectOtpCompilerNames.RecordCall);
                string tuple = Fresh();

                return "(" + Operand(value) + " is TupleTerm { Items.Count: " + Number(count) + " } " + tuple
                    + " && " + tuple + ".Items[0] is Atom { Name: " + emitter.Atom(record) + " })";
            case [T.Operator, _, DirectOtpCompilerNames.Unequal, object[] x, object[] y] when graph.Compiler
                && x is [N.Variable, _, _] && y is [N.Variable, _, _]:
                calls.Add(DirectOtpCompilerNames.UnequalCall);

                return Operand(x) + ".CompareTo(" + Operand(y) + ") != 0";
            case [N.Call, _, object[] remote, var arguments] when remote is [N.Remote, _, object[] owner, object[] function]
                && owner is [N.Literal, _, N.Erlang] && function is [N.Literal, _, N.IntegerGuard]
                && P.Each(arguments).ToArray() is [object[] value] && value is [N.Variable, _, _]:
                calls.Add(N.IntegerGuardMfa);

                return Operand(value) + " is Integer";
            case [N.Call, _, object[] atomRemote, var atomArguments] when graph.Service
                && atomRemote is [N.Remote, _, object[] atomModule, object[] atomFunction]
                && atomModule is [N.Literal, _, N.Erlang] && atomFunction is [N.Literal, _, N.AtomGuard]
                && P.Each(atomArguments).ToArray() is [object[] atom] && atom is [N.Variable, _, _]:
                calls.Add(N.AtomGuardMfa);

                return Operand(atom) + " is Atom";
            case [N.Call, _, object[] type, var tests] when graph.Server
                && type is [N.Remote, _, object[] typeModule, object[] typeFunction]
                && typeModule is [N.Literal, _, N.Erlang] && typeFunction is [N.Literal, _, string guard]
                && P.Each(tests).ToArray() is [object[] term] && term is [N.Variable, _, _]:
                var (call, pattern) = guard switch
                {
                    R.ListGuard => (R.ListCall, " is Nil or Cons"),
                    K.MapGuard when graph.Compiler => (K.MapCall, " is MapTerm"),
                    K.BooleanGuard when graph.Compiler => (C.BooleanCall, " is Atom { Name: ErlangBooleanAtoms.True or ErlangBooleanAtoms.False }"),
                    K.BitstringGuard when graph.Compiler => (K.BitstringCall, " is BitString"),
                    K.FunctionGuard when graph.Compiler => (K.FunctionCall, " is FunctionTerm"),
                    K.TupleGuard when graph.Compiler => (K.TupleCall, " is TupleTerm"),
                    K.NumberGuard when graph.Compiler => (K.NumberCall, " is Integer or FloatTerm"),
                    R.PidGuard => (R.PidCall, " is Pid"),
                    R.BinaryGuard => (R.BinaryCall, " is BitString { IsBinary: true }"),
                    DirectOtpLibraryNames.FloatGuard when graph.Library => (DirectOtpLibraryNames.FloatGuardCall, " is FloatTerm"),
                    _ => throw Unsupported(test)
                };
                calls.Add(call);

                return Operand(term) + pattern;
            case [N.Variable, _, _] when graph.Library:
                return Operand(row) + " is Atom { Name: ErlangBooleanAtoms.True }";
            case [T.Operator, _, S.Exact or T.ExactMismatch, object[] x, object[] y] when graph.Compiler
                && x is [N.Variable, _, _] && y is [N.EmptyList, _]:
                calls.Add(row[2] is S.Exact ? S.ExactCall : T.ExactComparison);

                return Operand(x) + (row[2] is S.Exact ? " is Nil" : " is not Nil");
            case [T.Operator, _, S.Exact, object[] op, object[] literal] when graph.Library && op is [T.Operator, _, DirectOtpManagerNames.Shift, _, _]:
                return ShiftGuard(op, literal);
            case [T.Operator, _, S.Exact or T.ExactMismatch, object[] op, object[] literal] when graph.Library
                && (op is [T.Operator, _, DirectOtpManagerNames.And, _, _]
                    || graph.Compiler && op is [T.Operator, _, DirectOtpManagerNames.Remainder, _, _]):
                return IntegerTest(op, literal, row[2] is S.Exact);
            case [T.Operator, _, T.ExactMismatch, object[] x, object[] y] when graph.Library && y is [N.Integer, _, _]:
                calls.Add(T.ExactComparison);

                return "!" + Operand(x) + ".Equals(" + Operand(y) + ")";
            case [T.Operator, _, S.Exact, object[] x, object[] y] when graph.Library && y is [N.Integer, _, _]:
                calls.Add(S.ExactCall);

                return Operand(x) + ".Equals(" + Operand(y) + ")";
            case [T.Operator, _, T.Equal, object[] x, object[] y] when graph.Library
                && x is [N.Variable, _, _] && y is [N.Variable, _, _]:
                calls.Add(T.Comparison);

                return Operand(x) + ".CompareTo(" + Operand(y) + ") == 0";
            case [T.Operator, _, R.OrElse, var one, var two] when graph.Server:
                calls.Add(R.OrElseCall);

                return "(" + code.JoinConditions([Guard(one), Guard(two)], "||", 2) + ")";
            case [T.Operator, _, T.Equal, object[] value, object[] choice] when graph.Server
                && value is [N.Variable, _, _] && choice is [N.Literal, _, string label]:
                calls.Add(T.Comparison);

                return Operand(value) + " is Atom { Name: " + emitter.Atom(label) + " }";
            case [T.Operator, _, T.ExactMismatch, object[] remoteNode, object[] localNode] when graph.Server
                && remoteNode is [N.Call, _, _, _] && localNode is [N.Call, _, _, _]:
                return RemoteNode(remoteNode, localNode);
            case [T.Operator, _, T.ExactMismatch or S.Exact, object[] x, object[] y] when graph.Server
                && x is [N.Variable, _, _] && y is [N.Variable, _, _]:
                bool exact = row[2] is S.Exact;
                calls.Add(exact ? S.ExactCall : T.ExactComparison);

                return (exact ? "" : "!") + Operand(x) + ".Equals(" + Operand(y) + ")";
            case [T.Operator, _, S.Not, var operand] when graph.Service:
                calls.Add(S.NotCall);

                return "!(" + Guard(operand) + ")";
            case [T.Operator, _, T.ExactMismatch, object[] lhs, object[] rhs] when graph.Service
                && lhs is [N.Variable, _, _] && rhs is [N.Literal, _, string excluded]:
                calls.Add(T.ExactComparison);

                return Operand(lhs) + " is not Atom { Name: " + emitter.Atom(excluded) + " }";
            case [T.Operator, _, S.Exact, object[] argument, object[] literal] when graph.Service
                && argument is [N.Variable, _, _] && literal is [N.Literal, _, string name]:
                calls.Add(S.ExactCall);

                return Operand(argument) + " is Atom { Name: " + emitter.Atom(name) + " }";
            case [T.Operator, _, C.AndAlso, var left, var right]:
                calls.Add(C.AndAlsoCall);

                return code.JoinConditions([Guard(left), Guard(right)], "&&", 2);
            case [T.Operator, _, string op, var left, var right]:
                return Compare(op, left, right);
            default:
                throw Unsupported(test);
        }
    }

    private DirectOtpValue AndAlso(object[] expression, bool orElse = false)
    {
        calls.Add(orElse ? R.OrElseCall : C.AndAlsoCall);
        var value = Store(Value(expression[3]));
        var test = new DirectOtpValue(
            "DirectOtpControl.Continue",
            new DirectOtpValue("context"),
            FrameValue(SourceLine(expression[1])),
            value
        );
        code.Line("if (" + (orElse ? "!" : "") + code.Render(test) + ")");
        code.Begin();
        code.Line(value.Code + " = " + code.Render(Value(expression[4])) + ";");
        code.End();

        return value;
    }

    private DirectOtpValue Bind(object[] target, object source, int position)
    {
        var value = Store(Value(source));
        var conditions = new List<string>();
        var matcher = new DirectOtpPattern(
            emitter,
            variables,
            conditions,
            Fresh,
            true,
            true,
            graph.Library
        );
        matcher.Pattern(target, value.Code);
        if (conditions.Count == 0 && graph.Compiler)
            return value;
        if (conditions.Count == 0)
            throw Unsupported(target);
        code.Line("if (!(" + code.JoinConditions(conditions, "&&") + "))");
        code.Begin();
        code.Line("throw " + Frame(position) + ".Error(context, Term.Tuple(Term.A(ErlangErrorReasons.BadMatch), " + value.Code + "));");
        code.End();

        return value;
    }

    private DirectOtpValue TryThrow(object[] expression)
    {
        if (expression is not [C.Try, _, var body, var success, var errors, var after]
            || P.Each(success).Any() || P.Each(after).Any()
            || P.Each(errors).ToArray() is not [object[] clause]
            || clause is not [N.Clause, _, var patterns, var guards, var result] || P.Each(guards).Any()
            || P.Each(patterns).ToArray() is not [object[] head] || head is not [N.Tuple, _, var terms]
            || P.Each(terms).ToArray() is not [object[] kind, object[] reason, object[] trace]
            || kind is not [N.Literal, _, C.Throw] || reason is not [N.Variable, _, string variable]
            || trace is not [N.Variable, _, N.Ignored] || variables.ContainsKey(variable)
            || P.Each(result).ToArray() is not [object[] arg] || arg is not [N.Variable, _, string value] || value != variable)
            throw Unsupported(expression);
        graph.CatchesThrow = true;
        string destination = Fresh();
        string error = Fresh();
        code.Line("Term " + destination + ";");
        code.Line("try");
        code.Begin();
        var parent = variables;
        variables = new Dictionary<string, DirectOtpValue>(parent, StringComparer.Ordinal);
        Statements(P.Each(body).ToArray(), destination);
        variables = parent;
        code.End();
        code.Line("catch (ErlangException " + error + ") when (" + error + ".ExceptionClass == ErlangExceptionClasses.Throw)");
        code.Begin();
        code.Line(destination + " = " + error + ".Reason;");
        code.End();

        return new(destination);
    }

    private DirectOtpValue Catch(object[] expression)
    {
        if (caughtCall is not null || expression is not [C.Catch, _, object[] call] || call is not [N.Call, _, _, _])
            throw Unsupported(expression);
        string destination = Fresh();
        string error = Fresh();
        code.Line("Term " + destination + ";");
        code.Line("try");
        code.Begin();
        caughtCall = call;
        var result = Invoke(call, false, false);
        caughtCall = null;
        code.Line(destination + " = " + code.Render(result) + ";");
        code.End();
        code.Line("catch (ErlangException " + error + ")");
        code.Begin();
        code.Line(destination + " = DirectOtpControl.Caught(" + error + ");");
        code.End();

        return new(destination);
    }
}
