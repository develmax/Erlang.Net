using Erlang;
using Erlang.Compiler;
using System.Text;

internal sealed class FunctionLowering(ScalarEmitter scalar, StringBuilder code)
{
    public void Emit(
        FunctionDefinition function,
        string[] args,
        bool listFirst,
        string? listResult
    )
    {
        bool Self(Expr node) => node is Expr.Call { Module: null } call &&
            call.Function == function.Name && call.Arguments.Count == args.Length;

        var loop = function.Clauses.Any(c => Self(c.Body) || c.Body is Expr.List { Tail: Expr.Call rest } && Self(rest));
        var sliced = listFirst && function.Clauses.Any(c => c.Patterns[0] is Pattern.List);
        // A cons spine ending in a self call can append directly, without reversing or copying tails.
        var build = listResult != null && function.Clauses.Any(c => c.Body is Expr.List { Tail: Expr.Call });
        if (build)
            code.AppendLine($"var __built = new {listResult}();");
        if (sliced)
            code.AppendLine("int __offset = 0;");
        if (loop)
            code.AppendLine("while (true) {");
        var covered = false;
        foreach (var clause in function.Clauses)
        {
            if (covered)
                throw new NotSupportedException("Unreachable function clause");
            var scope = new Dictionary<string, string>();
            var tests = new List<string>();
            string? tail = null;
            var skip = 0;
            for (int i = 0; i < args.Length; i++)
            {
                var pattern = clause.Patterns[i];
                if (sliced && i == 0 && pattern is Pattern.List list)
                {
                    skip = list.Items.Count;
                    tests.Add($"{args[0]}.Count - __offset {(list.Tail is null ? "==" : ">=")} {skip}");
                    for (int j = 0; j < skip; j++)
                        Match(list.Items[j], $"{args[0]}[__offset + {j}]");
                    if (list.Tail is Pattern.Variable t && t.Name != "_")
                    {
                        tail = t.Name;
                        if (!scope.TryAdd(tail, Slice(args[0], skip)))
                            throw new NotSupportedException("Expected a fresh tail variable");
                    }
                    else if (list.Tail is not (null or Pattern.Any or Pattern.Variable))
                        throw new NotSupportedException("Expected a list tail variable");
                }
                else if (listFirst && i == 0 && pattern is Pattern.Literal { Value: Nil })
                    tests.Add($"{args[0]}.Count == {(sliced ? "__offset" : "0")}");
                else
                    Match(pattern, sliced && i == 0 ? Slice(args[0], 0) : args[i]);
            }

            void Match(Pattern pattern, string value)
            {
                if (pattern is Pattern.Variable { Name: "_" } or Pattern.Any)
                    return;
                if (pattern is Pattern.Variable variable && scope.TryAdd(variable.Name, value))
                    return;
                var bound = scalar.Bind([pattern], scope);
                scope = bound.Scope;
                tests.Add($"({value} is {bound.Pattern})");
                tests.AddRange(bound.Tests);
            }

            if (clause.Guard != null)
                tests.Add(scalar.Guard(clause.Guard, scope));
            covered = tests.Count == 0;
            if (!covered)
                code.AppendLine($"if ({string.Join(" && ", tests)})");
            code.AppendLine("{");
            var body = clause.Body;
            if (build && body is Expr.List { Tail: Expr.Call rest } cons)
            {
                foreach (var item in cons.Items)
                    code.AppendLine($"__built.Add({scalar.Expression(item, scope)});");
                body = rest;
            }
            if (body is Expr.Call call && Self(call))
            {
                var advance = tail != null && call.Arguments[0] is Expr.Variable first && first.Name == tail;
                var begin = advance ? 1 : 0;
                // Evaluate all arguments in the old environment before rebinding any parameter.
                for (var i = begin; i < args.Length; i++)
                    code.AppendLine($"var __next{i} = {scalar.Expression(call.Arguments[i], scope)};");
                for (var i = begin; i < args.Length; i++)
                    code.AppendLine($"{args[i]} = __next{i};");
                if (sliced)
                    code.AppendLine(advance ? $"__offset += {skip};" : "__offset = 0;");
                code.AppendLine("continue;");
            }
            else if (listResult != null && body is Expr.Literal { Value: Nil } or Expr.List { Tail: null })
            {
                if (!build)
                    code.AppendLine($"var __built = new {listResult}();");
                if (body is Expr.List values)
                    foreach (var item in values.Items)
                        code.AppendLine($"__built.Add({scalar.Expression(item, scope)});");
                code.AppendLine("return __built;");
            }
            else if (build)
            {
                code.AppendLine($"__built.AddRange({scalar.Expression(body, scope)});");
                code.AppendLine("return __built;");
            }
            else
                code.AppendLine($"return {scalar.Expression(body, scope)};");
            code.AppendLine("}");
        }
        if (!covered)
            code.AppendLine("throw new global::System.InvalidOperationException(\"function_clause\");");
        if (loop)
            code.AppendLine("}");
    }

    private static string Slice(string list, int skip) =>
        $"{list}.GetRange(__offset + {skip}, {list}.Count - __offset - {skip})";
}
