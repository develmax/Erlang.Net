using System.Text;
using System.Text.Json;
using System.Numerics;
using System.Globalization;
using Erlang;
using Erlang.Compiler;
using Env = System.Collections.Generic.Dictionary<string, string>;
using Id = (string Module, string Name, int Arity);
using Q = Erlang.Compiler.ComprehensionQualifier;

/// <summary>Compile the closed pass sources to direct CLR calls. No function AST or source reader is used at run time.</summary>
internal sealed class PassWriter(
    HashSet<Id> reachable,
    string output,
    Func<ModuleDefinition, string?, string, int, string> resolve,
    PassTailCalls tails,
    bool asn1
)
{
    private ModuleDefinition module = null!;
    private FunctionDefinition function = null!;
    // Bound the size of a Roslyn layout unit. Keep every Erlang function
    // intact and use its first MFA as the stable name of a continuation file.
    private const int LayoutUnitCharacters = 160 * 1024;

    // Like the atoms in loaded pass modules, literal and MFA names are
    // visible to *_to_existing_atom without interning arbitrary input.
    private readonly SortedSet<string> atoms = new(StringComparer.Ordinal);
    private bool hasSelfTailCall;
    private bool inCallback;
    private Id Current => (module.Name, function.Name, function.Arity);

    private Id Target(Expr.Call call) => (resolve(
        module,
        call.Module,
        call.Function,
        call.Arguments.Count
    ), call.Function, call.Arguments.Count);

    private int id;
    private int indent;
    private StringBuilder code = new();

    private string Fresh(string name = "v") => name + (++id);

    private void Line(string s) => code.Append(' ', indent * 4).AppendLine(s);

    private void Begin()
    {
        Line("{");
        indent++;
    }

    private void End()
    {
        indent--;
        Line("}");
    }

    private static string Quote(string s) => JsonSerializer.Serialize(s);

    private static string Join(IEnumerable<string> xs) => string.Join(", ", xs);

    private static IEnumerable<string> Numbers(int n, string prefix) => Enumerable.Range(0, n).Select(i => prefix + i);

    private static string Clean(string name) => string.Concat(name.Select(c => char.IsAsciiLetterOrDigit(c) || c == '_' ? c.ToString() : "_u" + ((int)c).ToString("x4")));

    private static string Name(string f, int a) => "Run_" + Clean(f) + "_" + a;

    private static string Class(string m) => "Pass_" + Clean(m);

    private string Temp(string value, string name = "temp")
    {
        string v = Fresh(name);
        Line("object " + v + " = " + value + ";");

        return v;
    }

    private string Block(Action body)
    {
        var hold = code;
        code = new();
        Begin();
        body();
        End();
        string text = code.ToString().TrimEnd();
        code = hold;

        return text;
    }

    private string Lambda(Expr x, Env env) => "() =>\n" + Block(() => Line("return " + Value(x, new(env)) + ";"));

    private string Invoke(string? m, string f, string[] args)
    {
        m = resolve(
            module,
            m,
            f,
            args.Length
        );
        if (reachable.Contains((m, f, args.Length)))
        {
            // The managed round trip must retain explicit remote calls even
            // when the pretty printer normally abbreviates auto-imports.
            if (module.Name == "erl_pp" && m == "erl_internal" && f == "bif" && args.Length == 3)
                return "Pass_erl_pp.AbbreviateBif(" + Join(args) + ")";

            return Class(m) + "." + Name(f, args.Length) + "(" + Join(args) + ")";
        }

        return (asn1 ? "Asn1Services.Call(" : "Builtin(") + Quote(m) + ", " + Quote(f) + ", new object[] { " + Join(args) + " })";
    }

    private string Literal(Term value)
    {
        switch (value)
        {
            case Atom { Name: PassSources.CompilerVersionParameter }:
                return "Text(CompilerBuildVersion)";
            case Atom atom:
                atoms.Add(atom.Name);

                return Quote(atom.Name);
            case Integer i:
                return i.Value >= long.MinValue && i.Value <= long.MaxValue ? i.Value.ToString(CultureInfo.InvariantCulture) + "L" : "BigInteger.Parse(" + Quote(i.Value.ToString()) + ")";
            case FloatTerm f:
                return f.Value.ToString("R", CultureInfo.InvariantCulture) + "D";
            case Nil:
                return "Empty";
            case TupleTerm tuple:
                return "new object[] { " + Join(tuple.Items.Select(Literal)) + " }";
            case MapTerm map:
                return "MapOf(" + Join(map.Entries.SelectMany(k => new[] { Literal(k.Key), Literal(k.Value) })) + ")";
            case BitString bits:
                return "new BitString(Convert.FromBase64String(" + Quote(Convert.ToBase64String(bits.ToArray())) + "), " + bits.BitLength + ")";
            case Cons cell:
                var parts = new List<Term>();
                Term tail = cell;
                while (tail is Cons link)
                {
                    parts.Add(link.Head);
                    tail = link.Tail;
                }

                if (tail is Nil && parts.All(x => x is Integer n && n.Value >= 0 && n.Value < 128))
                {
                    return "Text(" + Quote(Term.Text(value)) + ")";
                }

                return "ListOn(" + Literal(tail) + ", new object[] { " + Join(parts.Select(Literal)) + " })";
            default:
                throw new NotSupportedException(value.GetType().Name);
        }
    }

    private string PatternTest(
        Pattern p,
        string arg,
        Env e,
        bool fresh = false,
        string[]? destructure = null
    )
    {
        var parts = new List<string>();
        // Map keys use the surrounding scope. Binary field sizes can also see earlier segments.
        var initial = new Env(e);
        var shadow = new HashSet<string>();

        void Visit(Pattern pattern, string s)
        {
            switch (pattern)
            {
                case Pattern.Variable { Name: "_" } or Pattern.Any:
                    break;
                case Pattern.Variable bound:
                    if ((!fresh || !shadow.Add(bound.Name)) && e.TryGetValue(bound.Name, out var prior))
                    {
                        parts.Add("Same(" + s + ", " + prior + ")");
                    }
                    else
                    {
                        // A successful pattern projects an immutable input: arguments,
                        // match temporaries, tuple fields and cons cells are stable
                        // for the lifetime of this clause, including closures.
                        e[bound.Name] = s;
                    }

                    break;
                case Pattern.Literal { Value: Atom } literal:
                    parts.Add(s + " is " + Literal(literal.Value));
                    break;
                case Pattern.Literal literal:
                    parts.Add("Same(" + s + ", " + Literal(literal.Value) + ")");
                    break;
                case AliasPattern a:
                    Visit(a.Left, s);
                    Visit(a.Right, s);
                    break;
                case Pattern.Tuple tuple:
                    var nameTuple = Fresh("tuple");
                    parts.Add(s + " is object[] { Length: " + tuple.Items.Count + " } " + nameTuple);
                    for (int i = 0; i < tuple.Items.Count; i++)
                    {
                        Visit(tuple.Items[i], nameTuple + "[" + i + "]");
                    }

                    break;
                case Pattern.List list:
                    foreach (var item in list.Items)
                    {
                        string cell = Fresh("cons");
                        parts.Add(s + " is Link " + cell);
                        Visit(item, cell + ".Head");
                        s = cell + ".Tail";
                    }

                    if (list.Tail is null)
                    {
                        parts.Add("ReferenceEquals(" + s + ", Empty)");
                    }
                    else
                    {
                        Visit(list.Tail, s);
                    }

                    break;
                case MapPattern map:
                    var t = Fresh("map");
                    parts.Add(s + " is Table " + t);
                    foreach (var field in map.Fields)
                    {
                        var v = Fresh("entry");
                        parts.Add(t + ".Find(" + Pure(field.Key, initial) + ", out var " + v + ")");
                        Visit(field.Value, v);
                    }

                    break;
                case BitPattern b:
                    var buf = Fresh("bits");
                    var offset = Fresh("offset");
                    parts.Add(s + " is BitString " + buf);
                    parts.Add("StartBits(out var " + offset + ")");
                    foreach (var seg in b.Segments)
                    {
                        string res = Fresh("field");
                        var spec = seg.Specification;
                        parts.Add("ReadBits(" + buf + ", ref " + offset + ", " + Spec(spec, e) + ", out var " + res + ")");
                        Visit(seg.Value, res);
                    }

                    parts.Add(offset + " == " + buf + ".BitLength");
                    break;
                default:
                    throw new NotSupportedException(pattern.GetType().Name);
            }
        }

        if (destructure is null)
        {
            Visit(p, arg);
        }
        else
        {
            var arguments = ((Pattern.Tuple)p).Items;
            for (int i = 0; i < destructure.Length; i++)
            {
                Visit(arguments[i], destructure[i]);
            }
        }

        return parts.Count == 0 ? "true" : string.Join(" && ", parts);
    }

    private string Pure(Expr x, Env env) => x switch
    {
        Expr.Literal l => Literal(l.Value),
        Expr.Variable v => env[v.Name],
        _ => "Evaluate(" + Lambda(x, env) + ")"
    };

    private string Spec(BitSegment s, Env e) => Quote(s.Type) + ", " + (s.Size == null ? "null" : Pure(s.Size, e)) + ", " + s.Unit + ", " + Quote(s.Endian) + ", " + (s.Signed ? "true" : "false");

    private string Guard(Expr? x, Env env) => x switch
    {
        null => "true",
        Expr.GuardAlternatives alt => "(" + string.Join(" || ", alt.Items.Select(z => Guard(z, env))) + ")",
        _ => "Guard(" + Lambda(x, env) + ")"
    };

    private string Switch(
        IReadOnlyList<Clause> clauses,
        string[] inputs,
        Env env,
        string otherwise,
        bool tail = false,
        bool fresh = false
    )
    {
        string result = Fresh("result");
        var arms = new List<(string condition, Env locals, string body)>();
        foreach (var clause in clauses)
        {
            if (inputs.Length != clause.Patterns.Count)
            {
                throw new InvalidDataException(PassGenerationDiagnostics.InvalidArity);
            }

            var scope = new Env(env);
            var cond = inputs.Length == 0 ? "true" : PatternTest(
                new Pattern.Tuple(clause.Patterns),
                "",
                scope,
                fresh,
                inputs
            );
            if (clause.Guard != null)
            {
                string guard = Guard(clause.Guard, scope);
                cond = cond == "true" ? guard : cond + " && " + guard;
            }

            var hold = code;
            code = new();
            indent++;
            if (tail)
            {
                Tail(clause.Body, scope);
            }
            else
            {
                Line(result + " = " + Value(clause.Body, scope) + ";");
            }

            indent--;
            var body = code.ToString();
            code = hold;
            arms.Add((cond, scope, body));
            if (cond == "true")
            {
                break;
            }
        }

        // Only bindings common to every successful alternative escape a branch.
        var exports = new List<string>();
        if (!tail)
        {
            Line("object " + result + ";");
            foreach (var key in arms[0].locals.Keys)
            {
                if (!env.ContainsKey(key) && arms.All(a => a.locals.ContainsKey(key)))
                {
                    env[key] = Fresh("merged_" + Clean(key) + "_");
                    Line("object " + env[key] + ";");
                    exports.Add(key);
                }
            }
        }

        bool first = true;
        foreach (var arm in arms)
        {
            if (arm.condition != "true")
            {
                // A tail arm returns or transfers to the next iteration. Use
                // successive guards so that large function clause sets (notably
                // generated parsers) don't become deeply nested C# syntax trees.
                Line((first || tail ? "if (" : "else if (") + arm.condition + ")");
            }
            else if (!first && !tail)
            {
                Line("else");
            }

            bool nested = (!first && !tail) || arm.condition != "true";
            if (nested)
            {
                Begin();
            }

            code.Append(arm.body);
            foreach (string key in exports)
            {
                Line(env[key] + " = " + arm.locals[key] + ";");
            }

            if (nested)
            {
                End();
            }

            if (arm.condition == "true")
            {
                return result;
            }

            first = false;
        }

        if (!tail)
        {
            Line("else");
            Begin();
        }

        Line(otherwise == "" ? "throw;" : "throw " + otherwise + ";");
        if (!tail)
        {
            End();
        }

        return result;
    }

    // Self tail calls replace arguments after all argument expressions are evaluated.
    private void Tail(Expr x, Env env)
    {
        switch (x)
        {
            case Expr.Sequence s:
                foreach (var part in s.Items.SkipLast(1))
                {
                    Unused(part, env);
                }

                Tail(s.Items.Last(), env);

                return;
            case Expr.Block b:
                Tail(b.Body, env);

                return;
            case Expr.List { Items.Count: > 0, Tail: Expr.Call call } list
                when tails.Transfers(Current, Target(call)):
                // List heads and the tail see the same incoming bindings.
                // Force each head once before evaluating the call arguments.
                var headsScope = new Env(env);
                string[] heads = list.Items is [Expr.Variable or Expr.Literal]
                    ? [Temp(Value(list.Items[0], headsScope))]
                    : Args(list.Items, headsScope);
                var tailScope = new Env(env);
                var arguments = Args(call.Arguments, tailScope);
                var destination = Target(call);
                string owner = Class(destination.Module);
                string name = Name(destination.Name, destination.Arity);
                string actuals = "(" + Join(arguments) + ")";
                var shared = headsScope.Keys.Where(key => !env.ContainsKey(key) && tailScope.ContainsKey(key)).ToArray();
                if (shared.Length != 0)
                {
                    // Repeated bindings are compared after the tail returns.
                    string result = Temp(owner + "." + name + actuals);
                    foreach (string key in shared)
                    {
                        Line("if (!Same(" + headsScope[key] + ", " + tailScope[key] + "))");
                        Begin();
                        Line("throw Failure(\"badmatch\", " + tailScope[key] + ");");
                        End();
                    }

                    Line("return ListOn(" + result + ", new object[] { " + Join(heads) + " });");

                    return;
                }

                string step = owner + ".Step_" + name + actuals;
                foreach (string item in heads.Reverse())
                {
                    step = "TransferCons(" + item + ", () => " + step + ")";
                }

                Line("return " + step + ";");

                return;
            case Expr.Call c when !inCallback && Target(c) == Current:
                hasSelfTailCall = true;
                var args = Args(c.Arguments, env);
                for (int i = 0; i < args.Length; i++)
                {
                    Line("next" + i + " = " + args[i] + ";");
                }

                Line("continue;");

                return;
            case Expr.Call c when tails.Transfers(Current, Target(c)):
                // Force arguments in the caller, before any transfer. Step runs
                // only after the CLR has unwound this arm and its receive thunk.
                var target = Target(c);
                var values = Args(c.Arguments, env);
                string next = Class(target.Module) + ".Step_" + Name(target.Name, target.Arity);
                Line("return Transfer(() => " + next + "(" + Join(values) + "));");

                return;
            case Expr.Receive rec:
                Line("return " + Receive(rec, env, tail: true) + ";");

                return;
            case Expr.Try { After: null } attempt:
                TailTry(attempt, env);

                return;
            case Expr.Binary { Operator: "andalso" or "orelse" } binary:
                bool and = binary.Operator == "andalso";
                var left = Temp(Value(binary.Left, env));
                Line("if (" + (and ? "!" : "") + "Truth(" + left + "))");
                Begin();
                Line("return " + left + ";");
                End();
                Tail(binary.Right, new Env(env));

                return;
            case Expr.Case c:
                var test = Temp(Value(c.Value, env));
                Switch(
                    c.Clauses,
                    [test],
                    env,
                    "Failure(\"case_clause\", " + test + ")",
                    true
                );

                return;
            case Expr.If f:
                Switch(
                    f.Clauses,
                    [],
                    env,
                    "Failure(\"if_clause\")",
                    true
                );

                return;
            default:
                Line("return " + Value(x, env) + ";");

                return;
        }
    }

    private void Unused(Expr x, Env env) => Line("_ = " + Value(x, env) + ";");

    private string[] Args(IEnumerable<Expr> xs, Env env)
    {
        // Arguments see the same incoming scope. Evaluate each once in source order
        // and check repeated bindings before entering the continuation.
        var before = new Env(env);
        var args = new List<string>();
        foreach (var x in xs)
        {
            var copy = new Env(before);
            string s = Value(x, copy);
            args.Add(x is Expr.Variable or Expr.Literal ? s : Temp(s));
            foreach (var kv in copy)
            {
                if (before.ContainsKey(kv.Key))
                {
                    continue;
                }

                if (env.TryGetValue(kv.Key, out string? prior))
                {
                    Line("if (!Same(" + prior + ", " + kv.Value + "))");
                    Begin();
                    Line("throw Failure(\"badmatch\", " + kv.Value + ");");
                    End();
                }
                else
                {
                    env[kv.Key] = kv.Value;
                }
            }
        }

        return args.ToArray();
    }

    private string Value(Expr x, Env env)
    {
        switch (x)
        {
            case Expr.Literal l:
                return Literal(l.Value);
            case Expr.Variable a:
                return env[a.Name];
            case Expr.Tuple t:
                return "new object[] { " + Join(Args(t.Items, env)) + " }";
            case Expr.List l:
                // Like tuple fields, head expressions and any explicit tail see
                // the same input bindings. Keep the call depth independent of
                // the number of elements in the source expression.
                var listValues = Args(l.Tail is null ? l.Items : l.Items.Append(l.Tail), env);
                var items = l.Tail is null ? listValues : listValues[..^1];
                string tail = l.Tail is null ? "Empty" : listValues[^1];

                return items.Length == 1
                    ? "new Link(" + items[0] + ", " + tail + ")"
                    : "ListOn(" + tail + ", new object[] { " + Join(items) + " })";
            case Expr.RecordConstruction rec:
                return Value(RecordExpressions.Create(rec), env);
            case Expr.RecordAccess r:
                return $"Record({Value(r.Value, env)}, {Quote(r.Name)}, {r.Arity})[{r.Index}]";
            case Expr.RecordTest r:
                return $"Bool(IsRecord({Value(r.Value, env)}, {Quote(r.Name)}, {r.Arity}))";
            case Expr.RecordUpdate u:
                var root = Temp(Value(u.Value, env));
                var fields = Args(u.Fields.Select(f => f.Value), env);
                var tuple = Fresh("record");
                Line($"var {tuple} = (object[])Record({root}, {Quote(u.Name)}, {u.Arity}).Clone();");
                for (int i = 0; i < fields.Length; i++)
                {
                    Line($"{tuple}[{u.Fields[i].Index}] = {fields[i]};");
                }

                return tuple;
            case Expr.Map m:
                string map = m.Base == null ? "Table.Empty" : "ExpectMap(" + Temp(Value(m.Base, env)) + ")";
                foreach (var f in m.Fields)
                {
                    var pair = Args([f.Key, f.Value], env);
                    map += ".Set(" + Join(pair) + ", " + (f.Exact ? "true" : "false") + ")";
                }

                return map;
            case Expr.Bits b:
                if (BitConstruction.TryCreateLiteral(b) is { } constant)
                {
                    return Literal(constant);
                }

                var segments = new List<string>();
                foreach (var s in b.Segments)
                {
                    segments.Add("Segment(" + Temp(Value(s.Value, env)) + ", " + Spec(s, env) + ", " + (s.IsStringLiteral ? "true" : "false") + ")");
                }

                return "BuildBits(new BitString[] { " + Join(segments) + " })";
            case Expr.Match match:
                var input = Temp(Value(match.Value, env));
                string testPattern = PatternTest(match.Pattern, input, env);
                if (testPattern != "true")
                {
                    Line("if (!(" + testPattern + "))");
                    Begin();
                    Line("throw Failure(\"badmatch\", " + input + ");");
                    End();
                }

                return input;
            case Expr.Block block:
                return Value(block.Body, env);
            case Expr.Sequence seq:
                foreach (var sub in seq.Items.SkipLast(1))
                {
                    Unused(sub, env);
                }

                return Value(seq.Items.Last(), env);
            case Expr.Binary { Operator: "andalso" or "orelse" } b:
                var val = Temp(Value(b.Left, env));
                var right = Block(() => Line("return " + Value(b.Right, new Env(env)) + ";"));

                return "(Truth(" + val + ") ? " + (b.Operator == "andalso" ? "Evaluate(() =>\n" + right + ") : \"false\"" : "\"true\" : Evaluate(() =>\n" + right + ")") + ")";
            case Expr.Binary binary:
                return "Binary(" + Quote(binary.Operator) + ", " + Join(Args([binary.Left, binary.Right], env)) + ")";
            case Expr.Unary unary:
                return "Unary(" + Quote(unary.Operator) + ", " + Value(unary.Operand, env) + ")";
            case Expr.Call call:
                return Invoke(call.Module, call.Function, Args(call.Arguments, env));
            case Expr.Apply apply:
                var target = Temp(Value(apply.Function, env));

                return "Apply(" + target + ", new object[] { " + Join(Args(apply.Arguments, env)) + " })";
            case Expr.FunctionReference fun:
                var a0 = Fresh("args");
                string[] names = Enumerable.Range(0, fun.Arity).Select(i => a0 + "[" + i + "]").ToArray();

                return "new Closure(" + fun.Arity + ", " + a0 + " => " + Invoke(null, fun.Name, names) + ", " + Quote(module.Name) + ", " + Quote(fun.Name) + ")";
            case Expr.Fun fn:
                var scope = new Env(env);
                string args = Fresh("args");
                string self = Fresh("callback");
                string[] values = Enumerable.Range(0, fn.Clauses[0].Patterns.Count).Select(i => args + "[" + i + "]").ToArray();
                if (fn.SelfName != null)
                {
                    Line("object " + self + " = null!;");
                    scope[fn.SelfName] = self;
                }

                string lambda = "new Closure(" + values.Length + ", " + args + " =>\n" + Block(() =>
                {
                    Line("return " + Switch(
                        fn.Clauses,
                        values,
                        scope,
                        "Failure(\"function_clause\")",
                        fresh: true
                    ) + ";");
                }) + ")";
                if (fn.SelfName == null)
                {
                    return lambda;
                }

                Line(self + " = " + lambda + ";");

                return self;
            case Expr.Case c:
                var test = Temp(Value(c.Value, env));

                return Switch(
                    c.Clauses,
                    [test],
                    env,
                    "Failure(\"case_clause\", " + test + ")"
                );
            case Expr.If f:
                return Switch(
                    f.Clauses,
                    [],
                    env,
                    "Failure(\"if_clause\")"
                );
            case Expr.Try attempt:
                return Try(attempt, env);
            case Expr.Catch c:
                return "CatchValue(" + Lambda(c.Operand, env) + ")";
            case Expr.Maybe maybe:
                return "Evaluate(() =>\n" + Block(() =>
                {
                    var child = new Env(env);
                    for (int i = 0; i < maybe.Items.Count; i++)
                    {
                        var item = maybe.Items[i];
                        string r;
                        if (item is Expr.MaybeMatch mm)
                        {
                            r = Temp(Value(mm.Value, child));
                            var condition = PatternTest(mm.Pattern, r, child);
                            if (condition != "true")
                            {
                                Line("if (!(" + condition + "))");
                                Begin();
                                var alt = maybe.Clauses.Count > 0 ? Switch(
                                    maybe.Clauses,
                                    [r],
                                    new Env(env),
                                    "Failure(\"else_clause\", " + r + ")"
                                ) : r;
                                Line("return " + alt + ";");
                                End();
                            }
                        }
                        else
                        {
                            r = Value(item, child);
                        }

                        Line((i == maybe.Items.Count - 1 ? "return " : "_ = ") + r + ";");
                    }
                }) + ")";
            case Expr.ListComprehension lc:
                return Collect(
                    lc.Qualifiers,
                    lc.Items,
                    env,
                    "list"
                );
            case Expr.MapComprehension mc:
                return Collect(
                    mc.Qualifiers,
                    mc.Fields.Select(f => (Expr)new Expr.Tuple([f.Key, f.Value])).ToArray(),
                    env,
                    "map"
                );
            case Expr.BinaryComprehension bc:
                return Collect(
                    bc.Qualifiers,
                    [bc.Body],
                    env,
                    "bits"
                );
            case Expr.Receive rec:
                return Receive(rec, env);
            default:
                throw new NotSupportedException(x.GetType().FullName);
        }
    }

    // Select a message without consuming unmatched ones. Capture the
    // successful bindings once, then execute the body outside the inbox lock.
    private string Receive(Expr.Receive expression, Env env, bool tail = false)
    {
        string Arm(Expr expression, Env scope)
        {
            if (!tail)
            {
                return Lambda(expression, scope);
            }

            var outer = inCallback;
            inCallback = true;
            string arm = "() =>\n" + Block(() => Tail(expression, new Env(scope)));
            inCallback = outer;

            return arm;
        }

        string timeout = expression.Timeout is null ? Quote("infinity") : Temp(Value(expression.Timeout, env));
        string after = expression.After is null ? "null" : Arm(expression.After, env);
        string message = Fresh("message");
        string matcher = Block(() =>
        {
            foreach (var clause in expression.Clauses)
            {
                var scope = new Env(env);
                string pattern = PatternTest(
                    new Pattern.Tuple(clause.Patterns),
                    "",
                    scope,
                    false,
                    [message]
                );
                string condition = clause.Guard is null
                    ? pattern : pattern + " && " + Guard(clause.Guard, scope);
                if (condition != "true")
                {
                    Line("if (" + condition + ")");
                    Begin();
                }

                Line("return " + Arm(clause.Body, scope) + ";");
                if (condition == "true")
                {
                    return;
                }

                End();
            }

            Line("return null;");
        });

        return "Receive(" + message + " => " + matcher + ", " + timeout + ", " + after + ")";
    }

    // The catch protects the body. Failures in the of-clauses escape this handler.
    private void TailTry(Expr.Try attempt, Env env)
    {
        var result = Fresh("tried");
        Line("object " + result + ";");
        Line("try");
        Begin();
        Line(result + " = " + Value(attempt.Body, new Env(env)) + ";");
        End();
        var exc = Fresh("exc");
        Line(attempt.Catches.Count == 0 ? "catch (Fault)" : "catch (Fault " + exc + ")");
        Begin();
        if (attempt.Catches.Count == 0)
        {
            Line("throw;");
        }
        else
        {
            var match = Temp(exc + ".Triple");
            Switch(
                attempt.Catches,
                [match],
                new Env(env),
                "",
                tail: true
            );
        }

        End();
        if (attempt.Clauses.Count == 0)
        {
            Line("return " + result + ";");
        }
        else
        {
            Switch(
                attempt.Clauses,
                [result],
                new Env(env),
                "Failure(\"try_clause\", " + result + ")",
                tail: true
            );
        }
    }

    private string Try(Expr.Try x, Env env)
    {
        var body = new Env(env);
        var result = Fresh("tried");
        var failed = Fresh("caught");
        string trial = Block(() =>
        {
            Line("object " + result + ";");
            if (x.Clauses.Count != 0)
            {
                Line("bool " + failed + " = false;");
            }

            Line("try");
            Begin();
            Line(result + " = " + Value(x.Body, body) + ";");
            End();
            var exc = Fresh("exc");
            Line(x.Catches.Count == 0 ? "catch (Fault)" : "catch (Fault " + exc + ")");
            Begin();
            if (x.Catches.Count == 0)
            {
                Line("throw;");
            }
            else
            {
                if (x.Clauses.Count != 0)
                {
                    Line(failed + " = true;");
                }

                var match = Temp(exc + ".Triple");
                string value = Switch(
                    x.Catches,
                    [match],
                    new Env(env),
                    ""
                );
                Line(result + " = " + value + ";");
            }

            End();
            if (x.Clauses.Count == 0)
            {
                Line("return " + result + ";");
            }
            else
            {
                Line("if (" + failed + ")");
                Begin();
                Line("return " + result + ";");
                End();
                Line("return " + Switch(
                    x.Clauses,
                    [result],
                    new Env(env),
                    "Failure(\"try_clause\", " + result + ")"
                ) + ";");
            }
        });
        if (x.After is null)
        {
            return "Evaluate(() =>\n" + trial + ")";
        }

        return "Evaluate(() =>\n" + Block(() =>
        {
            Line("try");
            code.AppendLine(trial);
            Line("finally");
            Begin();
            Unused(x.After, new Env(env));
            End();
        }) + ")";
    }

    private string Collect(
        IReadOnlyList<Q> quals,
        IReadOnlyList<Expr> pieces,
        Env input,
        string kind
    )
    {
        var result = Fresh("items");
        Line("var " + result + " = new List<object>();");
        var env = new Env(input);

        void Loop(int index)
        {
            if (index == quals.Count)
            {
                foreach (var expr in pieces)
                {
                    Line(result + ".Add(" + Value(expr, env) + ");");
                }

                return;
            }

            var q = quals[index];
            if (q is Q.Filter f)
            {
                string condition = Value(f.Expression, env);
                Line("if (Truth(" + condition + "))");
                Begin();
                Loop(index + 1);
                End();

                return;
            }

            IReadOnlyList<Q> generators = q is Q.Zip zip ? zip.Generators : [q];
            var pats = new List<Pattern>();
            var sources = new List<string>();
            bool strict = false;
            foreach (var g in generators)
            {
                switch (g)
                {
                    case Q.Generator gen:
                        pats.Add(gen.Pattern);
                        sources.Add("Each(" + Temp(Value(gen.Source, env)) + ")");
                        strict |= gen.Strict;
                        break;
                    case Q.BinaryGenerator gen:
                        int width = 0;
                        foreach (var segment in gen.Pattern.Segments)
                        {
                            if (segment.Specification.Size is not Expr.Literal { Value: Integer size }
                                || size.Value <= 0)
                            {
                                throw new NotSupportedException(gen.GetType().Name);
                            }

                            width = checked(width + (int)size.Value * segment.Specification.Unit);
                        }

                        pats.Add(gen.Pattern);
                        sources.Add("BinaryItems(" + Temp(Value(gen.Source, env)) + ", "
                            + width.ToString(CultureInfo.InvariantCulture) + ")");
                        strict |= gen.Strict;
                        break;
                    case Q.MapGenerator gen:
                        pats.Add(gen.Pattern);
                        sources.Add("MapItems(" + Temp(Value(gen.Source, env)) + ")");
                        strict |= gen.Strict;
                        break;
                    default:
                        throw new NotSupportedException(g.GetType().Name);
                }
            }

            string row = Fresh("item");
            string iterable = sources.Count == 1 ? sources[0] : "ZipAll(" + Join(sources) + ")";
            Line("foreach (object " + row + " in " + iterable + ")");
            Begin();
            string conditionText = PatternTest(
                pats.Count == 1 ? pats[0] : new Pattern.Tuple(pats),
                row,
                env,
                true
            );
            if (conditionText != "true")
            {
                Line("if (!(" + conditionText + "))");
                Begin();
                Line(strict ? "throw Failure(\"badmatch\", " + row + ");" : "continue;");
                End();
            }

            Loop(index + 1);
            End();
        }

        Loop(0);

        return kind switch
        {
            "map" => "MapFromPairs(" + result + ")",
            "bits" => "BuildBits(" + result + ".Cast<BitString>().ToArray())",
            _ => "From(" + result + ")"
        };
    }

    public void Write(ModuleDefinition source, string path, string[] notices)
    {
        var selected = source.DeclaredFunctions.Where(f => reachable.Contains((source.Name, f.Name, f.Arity))).ToArray();
        if (selected.Length == 0)
        {
            return;
        }

        module = source;
        code = new();
        indent = 0;
        Line("// <auto-generated/>");
        Line("// Pinned C# translation of OTP-29.2.1 " + path + ". See tools/Compiler/Erlang.CompilerPasses.");
        Line("// Distributed under the Apache-2.0 option of the source license.");
        foreach (var notice in notices)
        {
            Line(notice.TrimEnd());
        }

        Line("using Erlang;");
        Line("using System.Numerics;");
        Line("using static Erlang.Compiler.Passes.PassPrimitives;");
        Line("namespace Erlang.Compiler.Passes;");
        string name = Class(source.Name);
        string[] parts = path.Split('/');
        string group = parts is ["source", "lib", var library, ..] ? library : parts[0];
        string folder = Path.Combine(output, group);
        Directory.CreateDirectory(folder);
        string part = name;
        Line("internal static partial class " + name);
        Begin();
        string header = code.ToString();
        foreach (var f in selected)
        {
            function = f;
            id = 0;
            indent = 1;
            var hold = code;
            code = new();
            try
            {
                string method = Name(f.Name, f.Arity);
                WriteMethod(f, method);
                if (hold.Length > header.Length && hold.Length + code.Length > LayoutUnitCharacters)
                {
                    hold.AppendLine("}");
                    Save(folder, part, hold);
                    hold = new StringBuilder(header);
                    part = name + "." + method;
                }

                hold.Append(code);
            }
            catch (Exception e)
            {
                throw new InvalidDataException(PassGenerationDiagnostics.Translation(source.Name, f.Name, f.Arity), e);
            }

            code = hold;
        }

        indent = 1;
        End();
        Save(folder, part, code);
    }

    private void WriteMethod(FunctionDefinition f, string method)
    {
        hasSelfTailCall = false;
        string[] arguments = Numbers(f.Arity, "arg").ToArray();
        string failure = "NoClause(" + Quote(module.Name) + ", " + Quote(f.Name) + ", new object[] { " + Join(arguments) + " })";
        indent++;
        Switch(
            f.Clauses,
            arguments,
            new Env(),
            failure,
            tail: true
        );
        indent--;
        var body = code;
        code = new();

        var parameters = hasSelfTailCall ? Numbers(f.Arity, "next") : arguments;
        Line("// " + module.Name + ":" + f.Name + "/" + f.Arity);
        if (tails.HasEntry(Current))
        {
            Line("internal static object " + method + "(" + Join(arguments.Select(s => "object " + s)) + ")");
            Begin();
            Line("return CompleteTransfers(Step_" + method + "(" + Join(arguments) + "));");
            End();
            code.AppendLine();
            method = "Step_" + method;
        }

        Line("internal static object " + method + "(" + Join(parameters.Select(s => "object " + s)) + ")");
        Begin();
        if (hasSelfTailCall)
        {
            // Retain each iteration's bindings for closures and simultaneous
            // argument replacement (in particular f(A,B) -> f(B,A)).
            Line("while (true)");
            Begin();
            for (int i = 0; i < arguments.Length; i++)
            {
                Line("object " + arguments[i] + " = next" + i + ";");
            }

            code.Append(body);
            End();
        }
        else
        {
            code.Append(body);
        }

        End();
        code.AppendLine();
    }

    private static void Save(string folder, string part, StringBuilder contents)
    {
        // Two MFAs must never silently overwrite one another, even on a
        // case-insensitive file system.
        using var stream = new FileStream(Path.Combine(folder, part + ".cs"), FileMode.CreateNew);
        using var writer = new StreamWriter(stream);
        writer.Write(contents.ToString().ReplaceLineEndings("\n"));
    }

    private IEnumerable<(string Name, int Arity)> ReachableExports(ModuleDefinition source)
        => source.DeclaredExports
            .Where(export => reachable.Contains((source.Name, export.Name, export.Arity)))
            .OrderBy(export => export.Name, StringComparer.Ordinal)
            .ThenBy(export => export.Arity);

    private static string Key(ModuleDefinition source, (string Name, int Arity) export)
        => Join([Quote(source.Name), Quote(export.Name), export.Arity.ToString(CultureInfo.InvariantCulture)]);

    public void WriteExports(IEnumerable<ModuleDefinition> modules)
    {
        // Only statically reached exports are available to apply/3. Never resolve user types or assemblies.
        code = new();
        indent = 0;
        Line("// <auto-generated/>");
        Line("// Closed set of dynamically callable exports. See tools/Compiler/Erlang.CompilerPasses.");
        Line("namespace Erlang.Compiler.Passes;");
        string exportClass = asn1 ? "Asn1Exports" : "PassExports";
        Line("internal static class " + exportClass);
        Begin();
        foreach (var (moduleName, functionName, _) in reachable)
        {
            atoms.Add(moduleName);
            atoms.Add(functionName);
        }

        Line("private static readonly HashSet<string> Atoms = new(StringComparer.Ordinal)");
        Begin();
        foreach (string atom in atoms)
        {
            Line(Quote(atom) + ",");
        }

        End();
        Line(";");
        Line("internal static bool ContainsAtom(string name) => Atoms.Contains(name);");
        var compiled = reachable.Select(function => function.Module).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);
        Line("internal static bool HasModule(string name) => name is " + string.Join(" or ", compiled.Select(Quote)) + ";");
        Line("private static readonly HashSet<(string Module, string Name, int Arity)> Exports = new()");
        Begin();
        foreach (var source in modules.OrderBy(m => m.Name, StringComparer.Ordinal))
        {
            foreach (var export in ReachableExports(source))
            {
                Line("(" + Key(source, export) + "),");
            }
        }

        End();
        Line(";");
        Line("internal static bool IsExported(string module, string name, int arity) => Exports.Contains((module, name, arity));");
        Line("internal static object Call(string module, string name, object[] args)");
        Begin();
        Line("return (module, name, args.Length) switch");
        Begin();
        foreach (var source in modules.OrderBy(m => m.Name, StringComparer.Ordinal))
        {
            foreach (var export in ReachableExports(source))
            {
                string key = Key(source, export);
                string args = Join(Enumerable.Range(0, export.Arity).Select(i => "args[" + i + "]"));
                Line("(" + key + ") => " + Class(source.Name) + "." + Name(export.Name, export.Arity) + "(" + args + "),");
            }
        }

        Line("_ => throw PassPrimitives.Failure(\"undef\")");
        End();
        Line(";");
        End();
        End();
        Save(output, exportClass, code);
    }
}
