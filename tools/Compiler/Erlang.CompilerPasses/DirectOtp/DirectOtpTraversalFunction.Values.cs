using P = Erlang.Compiler.Passes.PassPrimitives;
using N = DirectOtpNames;
using T = DirectOtpTraversalNames;
using C = DirectOtpControlNames;
using S = DirectOtpServiceNames;
using R = DirectOtpServerNames;
using M = DirectOtpManagerNames;
using L = DirectOtpLibraryNames;
using static DirectOtpClause;

internal sealed partial class DirectOtpTraversalFunction
{
    private DirectOtpValue Store(DirectOtpValue value)
    {
        string local = Fresh();
        code.Line("Term " + local + " = " + code.Render(value) + ";");

        return new(local);
    }

    private DirectOtpValue Value(object node)
    {
        if (node is not object[] fields)
            throw Unsupported(node);
        switch (fields)
        {
            case [N.Variable, _, string variable] when variables.TryGetValue(variable, out var value):
                return value;
            case [N.Literal, _, string atom]:
                return new("Term.A(" + emitter.Atom(atom) + ")");
            case [L.Fraction, _, double number] when graph.Library && double.IsFinite(number):
                return new("new FloatTerm(" + number.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "D)");
            case [N.Integer or T.Character, _, long number]:
                return new("Term.I(" + Number(number) + ")");
            case [T.String, _, var chars]:
                var text = P.Each(chars).Select(c => new DirectOtpValue("Term.I(" + Number((long)c) + ")")).ToArray();

                return text.Length == 0 ? new("Nil.Value") : new("Term.List", text);
            case [DirectOtpSegmentNames.Binary, var point, var parts] when graph.Compiler && !graph.Data:
                return WriteBinary(SourceLine(point), parts);
            case [L.Comprehension or T.Comprehension, _, _, var filters] when graph.Compiler && !graph.Data
                && P.Each(filters).FirstOrDefault() is object[] source && source is [L.MapGenerator, _, _, _]:
                return ProjectMap(fields);
            case [L.Comprehension, _, _, _] when graph.Library:
                return FilterMap(fields);
            case [N.Map, _, _, _] when graph.Compiler:
                return UpdateFields(fields);
            case [N.Map, _, _, _] when graph.Library:
                return PutField(fields);
            case [N.Map, _, var fieldsValue] when graph.Server:
                return Map(fieldsValue);
            case [N.Tuple, _, var items]:
                var entries = P.Each(items).Select(Value).ToArray();

                return entries.Length == 0 ? new("Term.Tuple()") : new("Term.Tuple", entries);
            case [N.EmptyList, _]:
                return new("Nil.Value");
            case [N.List, _, var head, var tail]:
                return new("new Cons", Value(head), Value(tail));
            case [T.Lambda, _, object[] external] when graph.Compiler && external is [N.Function, object[] module, object[] target, object[] size]
                && module is [N.Literal, _, N.Erlang] && target is [N.Literal, _, S.Less or C.AtMost or C.AtLeast]
                && size is [N.Integer, _, 2L]:
                return ExternalIdentity(N.Erlang, (string)target[2], 2);
            case [T.Lambda, _, object[] external] when graph.Module == DirectOtpCallTypeNames.Module
                && external is [N.Function, object[] module, object[] target, object[] size]
                && module is [N.Literal, _, N.Erlang] && target is [N.Literal, _, DirectOtpCompilerNames.BooleanGuard]
                && size is [N.Integer, _, 1L]:
                return ExternalIdentity(N.Erlang, DirectOtpCompilerNames.BooleanGuard, 1);
            case [T.Lambda, _, object[] external] when graph.Compiler && !graph.Data
                && external is [N.Function, object[] module, object[] target, object[] size]
                && module is [N.Literal, _, DirectOtpSharingNames.Sets]
                && target is [N.Literal, _, DirectOtpSharingNames.AddElement]
                && size is [N.Integer, _, 2L]:
                return ExternalIdentity(DirectOtpSharingNames.Sets, DirectOtpSharingNames.AddElement, 2);
            case [T.Lambda, _, _] when graph.Library:
                return Closure(fields);
            case [N.Match, var location, object[] pattern, var subject] when graph.Compiler:
                return Bind(pattern, subject, SourceLine(location));
            case [N.Call, _, object[] primitive, var parameters] when graph.Compiler && !graph.Data
                && primitive is [N.Remote, _, object[] module, object[] predicate]
                && module is [N.Literal, _, N.Erlang] && predicate is [N.Literal, _, N.IntegerGuard]
                && P.Each(parameters).ToArray() is [object[] value] && value is [N.Variable, _, _]:
                return new("DirectOtpControl.Boolean(" + Guard(fields) + ")");
            case [N.Call, _, _, _]:
                return Invoke(fields, false, false);
            case [DirectOtpCompilerNames.Maybe, _, _, _] when graph.Compiler && !graph.Data:
                return Maybe(fields);
            case [N.Case, _, _, _]:
                return Case(fields, false);
            case [C.Try, _, _, _, var failures, _] when graph.Compiler && !graph.Data && P.Each(failures).Any(ClassHandler):
                return TryErrors(fields);
            case [C.Try, _, _, _, _, _] when graph.Compiler:
                return TryHandler(fields);
            case [C.Try, _, _, var success, _, _] when graph.Server && P.Each(success).Any():
                return TryResult(fields);
            case [C.Try, _, _, _, _, _] when graph.Control:
                return TryThrow(fields);
            case [C.Catch, _, _] when graph.Control:
                return Catch(fields);
            case [T.Operator, _, S.Not, object[] test] when graph.Data && test is [N.Call, _, object[] remote, var inputs]
                && remote is [N.Remote, _, object[] namespaceTerm, object[] predicate]
                && namespaceTerm is [N.Literal, _, N.Erlang] && predicate is [N.Literal, _, N.IntegerGuard]
                && P.Each(inputs).ToArray() is [object[] item] && item is [N.Variable, _, _]:
                // OTP uses is_integer followed by exact comparison to false.
                calls.Add(S.NotCall);
                calls.Add(N.IntegerGuardMfa);
                graph.NegatedIntegerTest = true;

                return new("DirectOtpControl.Boolean(" + Operand(item) + " is not Integer)");
            case [T.Operator, var at, S.Not, var test] when graph.Manager:
                // The release can lower a boolean negation to branch tests
                // with an explicit badarg fallback via erlang:error/1.
                if (graph.Library)
                    calls.Add(T.ErrorCall);
                object[] owner = [N.Literal, at, N.Erlang];
                object[] function = [N.Literal, at, S.Not];
                object[] callee = [N.Remote, at, owner, function];

                return Invoke([N.Call, at, callee, P.From([test])], false, false);
            case [T.Operator, _, S.Exact, var x, var y] when graph.Library:
                calls.Add(S.ExactCall);

                return new("DirectOtpControl.Boolean(" + code.Render(Value(x)) + ".Equals(" + code.Render(Value(y)) + "))");
            case [T.Operator, _, R.OrElse, _, _] when graph.Library:
                return AndAlso(fields, true);
            case [T.Operator, _, T.ExactMismatch, var x, var y] when graph.Manager:
                calls.Add(T.ExactComparison);

                return new("DirectOtpControl.Boolean(!" + code.Render(Value(x)) + ".Equals(" + code.Render(Value(y)) + "))");
            case [T.Operator, _, C.AndAlso, _, _] when graph.Control:
                return AndAlso(fields);
            case [T.Operator, _, S.Add or S.Subtract, object[] operand] when graph.Compiler && !graph.Data && operand is [L.Fraction, _, double magnitude]:
                return Value(new object[] { L.Fraction, operand[1], fields[2] is S.Add ? magnitude : -magnitude });
            case [T.Operator, _, S.Add, object[] literal] when graph.Data && literal is [N.Integer, _, long positive]:
                return new("Term.I(" + Number(positive) + ")");
            case [T.Operator, _, S.Subtract, object[] literal] when graph.Service && literal is [N.Integer, _, long value]:
                return new("Term.I(" + Number(checked(-value)) + ")");
            case [T.Operator, _, S.Subtract, object[] power, object[] endpoint] when graph.Module == DirectOtpCallTypeNames.Module
                && power is [T.Operator, _, L.LeftShift, _, _] && endpoint is [N.Integer, _, 1L]:
                return new(Operand(fields));
            case [T.Operator, var at, L.BitwiseNot or S.Subtract, var operand] when graph.Library:
                return Unary(at, (string)fields[2], operand);
            case [T.Operator, var at, L.LeftShift or L.ExclusiveOr or L.IntegerDivision, var x, var y] when graph.Library:
                return Arithmetic(
                    at,
                    (string)fields[2],
                    x,
                    y
                );
            case [S.Block, _, var sequence] when graph.Service:
                var statements = P.Each(sequence).ToArray();

                return AssemblerAtomPair(statements) ?? Block(statements);
            case [S.If, var position, var clauses] when graph.Service:
                return Conditional(P.Each(clauses).ToArray(), SourceLine(position));
            case [T.Operator, _, T.Append, object[] projection, object[] end] when graph.Data
                && projection is [T.Comprehension, _, _, _]:
                return ProjectList(projection, end);
            case [T.Operator, _, T.Append, object[] prefix, var suffix] when graph.Service
                && prefix is [N.List, _, var item, object[] rest] && rest is [N.EmptyList, _]:
                calls.Add(S.AppendCall);

                return new("new Cons", Value(item), Value(suffix));
            case [T.Operator, var at, T.Append, object[] a, object[] b] when graph.Server
                && (a is [T.String, _, _] || b is [T.String, _, _]):
                return Arithmetic(
                    at,
                    T.Append,
                    a,
                    b
                );
            case [T.Operator, var line, M.And or M.Or or M.Shift or M.Divide or M.Remainder or T.Append, var x, var y] when graph.Manager:
                return Arithmetic(
                    line,
                    (string)fields[2],
                    x,
                    y
                );
            case [T.Operator, var line, DirectOtpCompilerNames.Remove, var x, var y] when graph.Compiler:
                return Arithmetic(
                    line,
                    (string)fields[2],
                    x,
                    y
                );
            case [T.Operator, var line, S.Add or S.Subtract or S.Multiply, var x, var y] when graph.Service:
                return Arithmetic(
                    line,
                    (string)fields[2],
                    x,
                    y
                );
            case [T.Operator, _, string comparison, var left, var right] when graph.Control:
                return new("DirectOtpControl.Boolean(" + Compare(
                    comparison,
                    left,
                    right,
                    evaluate: true
                ) + ")");
            case [T.Comprehension, _, _, _]:
                return Comprehension(fields);
            default:
                throw Unsupported(node);
        }
    }

    private DirectOtpValue Case(object[] expression, bool tail)
    {
        var subject = Store(Value(expression[2]));
        string? destination = tail ? null : Fresh();
        if (destination is not null)
            code.Line("Term " + destination + ";");
        if (!Clauses(P.Each(expression[3]).ToArray(), [subject.Code], destination))
        {
            if (!tail)
            {
                code.Line("else");
                code.Begin();
            }
            code.Line("throw " + Frame(SourceLine(expression[1])) + ".Case(context, " + subject.Code + ");");
            if (!tail)
                code.End();
        }

        return new(destination ?? string.Empty);
    }

    private DirectOtpValue Invoke(object[] call, bool tail, bool discarded)
    {
        if (call is not [N.Call, var position, object[] target, var source])
            throw Unsupported(call);
        var expressions = P.Each(source).ToArray();
        if (graph.Library && target is [N.Literal, _, string inlineMethod]
            && graph.Expand(
                DirectOtpEmitter.Mfa(name, arity),
                inlineMethod,
                SourceLine(position),
                expressions
            ) is { } expanded)
            return Invoke(expanded, tail, discarded);
        DirectOtpValue[] args;
        if (target is [N.Remote, _, object[] listModule, object[] map]
            && listModule is [N.Literal, _, T.Lists] && map is [N.Literal, _, N.Map]
            && !(graph.Data && expressions is [object[] argument, _] && argument is [N.Variable, _, _]))
        {
            if (expressions is not [object[] lambda, var list])
                throw Unsupported(call);
            var (function, captures) = graph.Lift(DirectOtpEmitter.Mfa(name, arity), lambda, variables);
            int size = captures.Length + 1;
            calls.Add(graph.Local(function, size));
            var closure = Store(new DirectOtpValue(
                "DirectOtpClosure.Create",
                new DirectOtpValue("context"),
                new DirectOtpValue("Module"),
                new DirectOtpValue(emitter.Atom(function)),
                new DirectOtpValue("A.Fingerprint_" + graph.Module),
                new DirectOtpValue("[", captures.Select(variable => variables[variable]).ToArray()),
                new DirectOtpValue(DirectOtpEmitter.Method(function, size))
            ));
            args = [closure, Value(list)];
        }
        else
        {
            args = expressions.Select(Value).ToArray();
        }
        int location = SourceLine(position);
        var arguments = new DirectOtpValue("[", args);
        DirectOtpValue invocation;
        bool inlined = false;
        switch (target)
        {
            case [N.Literal, _, string local]:
                if (graph.Data && graph.Module == DirectOtpXmlNames.Module)
                    CheckXmlRoute(call, local, expressions);
                calls.Add(graph.Local(local, args.Length));
                if (graph.Manager && ReferenceEquals(caughtCall, call))
                    graph.CaughtLocals.Add(DirectOtpEmitter.Mfa(local, args.Length));
                if (Same(local, args.Length) && (tail || !graph.Library))
                {
                    if (!tail)
                        throw Unsupported(call);
                    code.Line("args = " + code.Render(arguments) + ";");
                    code.Line("continue;");

                    return new(string.Empty);
                }
                if (graph.ExpandedLookup(local, args.Length) is { } lookup)
                {
                    if (tail || discarded)
                        throw Unsupported(call);

                    return ApplyInline(lookup, args, separateScope: true);
                }
                if (graph.Inline(local, args.Length))
                {
                    var parameters = new List<DirectOtpValue> { new("context"), arguments };
                    if (graph.Export(local, args.Length))
                        parameters.Add(new("true"));
                    invocation = new DirectOtpValue(DirectOtpEmitter.Method(local, args.Length), parameters.ToArray());
                    inlined = true;
                    break;
                }
                bool folded = graph.Folded(local, args.Length);
                if (folded || graph.InlineCallback(local, args.Length))
                {
                    if (tail && !folded)
                        throw Unsupported(call);
                    invocation = new DirectOtpValue(
                        DirectOtpEmitter.Method(local, args.Length),
                        new DirectOtpValue("context"),
                        arguments,
                        new DirectOtpValue(FrameOperation),
                        new DirectOtpValue(FrameArity)
                    );
                    if (folded && !tail && graph.FoldedRemoteLine(local, args.Length) is int forwardedLine)
                        location = forwardedLine;
                    else
                        inlined = true;
                    break;
                }
                location = graph.CallLine(local, args.Length, location);
                invocation = new DirectOtpValue(
                    DirectOtpEmitter.Method(local, args.Length),
                    new DirectOtpValue("context"),
                    arguments
                );
                break;
            case [N.Variable, _, string anonymous] when graph.Library && localLambdas.TryGetValue(anonymous, out var clause):
                if (tail || discarded)
                    throw Unsupported(call);

                return ApplyInline(clause, args);
            case [N.Variable, _, string callback] when graph.Library && (args.Length is 1 or 2 || graph.Compiler && args.Length == 3)
                && variables.TryGetValue(callback, out var variable):
                callbacks.Add(DirectOtpEmitter.Mfa(callback, args.Length));
                invocation = new DirectOtpValue(
                    tail ? "DirectOtpLibrary.InvokeTail" : "DirectOtpTraversal.Invoke",
                    new DirectOtpValue("context"),
                    FrameValue(location),
                    variable,
                    arguments
                );
                inlined = true;
                break;
            case [N.Variable, _, string callback] when tail && graph.InlineCallback(name, arity)
                && variables.TryGetValue(callback, out var function) && args.Length == 1:
                callbacks.Add(DirectOtpEmitter.Mfa(callback, args.Length));
                invocation = new DirectOtpValue(
                    "DirectOtpTraversal.Invoke",
                    new DirectOtpValue("context"),
                    new DirectOtpValue(
                        "new CollectionFrame",
                        new DirectOtpValue("Module"),
                        new DirectOtpValue("caller"),
                        new DirectOtpValue("callerArity"),
                        new DirectOtpValue(Number(location))
                    ),
                    function,
                    arguments
                );
                break;
            case [N.Remote, _, object[] receiver, object[] method] when graph.Data && graph.Module == DirectOtpXmlNames.Module
                && receiver is [N.Variable, _, string xmlOwner] && method is [N.Literal, _, DirectOtpXmlNames.Inherit]
                && variables.TryGetValue(xmlOwner, out var selectedModule) && args.Length == 0 && !tail && !discarded:
                invocation = XmlInheritance(call, xmlOwner, selectedModule);
                break;
            case [N.Remote, _, object[] selected, object[] action] when graph.Control && ReferenceEquals(caughtCall, call) && args.Length == 2
                && selected is [N.Variable, _, string ownerName] && action is [N.Variable, _, string selectedName]
                && variables.TryGetValue(ownerName, out var dynamicOwner) && variables.TryGetValue(selectedName, out var dynamicName):
                callbacks.Add(ownerName + ":" + DirectOtpEmitter.Mfa(selectedName, args.Length));
                invocation = new DirectOtpValue(
                    "DirectOtpControl.Apply",
                    new DirectOtpValue("context"),
                    dynamicOwner,
                    dynamicName,
                    arguments
                );
                break;
            case [N.Remote, _, object[] module, object[] name] when module is [N.Literal, _, string owner]
                && name is [N.Literal, _, string operationName]:
                bool mapSize = RewriteMapSize(ref owner, ref operationName, args.Length);
                if (graph.Service && owner == S.Maps && operationName == S.Get && args.Length == 2)
                {
                    owner = N.Erlang;
                    operationName = S.MapGet;
                }
                if (graph.Server && owner == S.Maps && operationName == R.IsKey && args.Length == 2)
                {
                    owner = N.Erlang;
                    operationName = R.MapKey;
                }
                string key = graph.External(owner, operationName, args.Length);
                if (graph.Module == DirectOtpUtilityNames.Environment && key == DirectOtpUtilityNames.TruncateCall)
                    CheckRangeGrowth(call, expressions);
                if (graph.Data && graph.Module == DirectOtpXmlNames.Module)
                    CheckXmlApplication(
                        call,
                        key,
                        expressions,
                        tail
                    );
                else if (key == DirectOtpSsaNames.Apply)
                    MarkPureApplication(call, expressions);
                if (key == R.SendTarget && !ReferenceEquals(call, send))
                    throw Unsupported(call);
                if (key == R.DefaultGet && !graph.Compiler && (expressions is not [object[] literal, object[] sourceMap, object[] fallback]
                    || literal is not [N.Literal, _, _] || sourceMap is not [N.Variable, _, _]
                    || fallback is not [N.EmptyList, _]))
                    throw Unsupported(call);
                if (key == R.DefaultGet)
                {
                    calls.Add(T.ErrorCall);
                    code.Arguments(
                        "DirectOtpServer.RequireMap(",
                        ["context", "Module", FrameOperation, FrameArity, code.Render(args[1])],
                        ");"
                    );
                }
                if (key == R.Fold)
                {
                    if (expressions is not [object[] fun, _, _] || fun is not [N.Variable, _, string functionName])
                        throw Unsupported(call);
                    callbacks.Add(DirectOtpEmitter.Mfa(functionName, 2));
                }
                if (key == S.SetElement && !recordUpdates.Remove(call))
                    throw Unsupported(call);
                graph.Callbacks(key, expressions, callbacks);
                calls.Add(key switch
                {
                    S.PrimitiveMapGet when graph.Module != DirectOtpSsaNames.Module => S.SourceMapGet,
                    R.PrimitiveIsKey => R.SourceIsKey,
                    DirectOtpCompilerNames.MapSizeCall when mapSize => DirectOtpAssemblerNames.SourceMapSize,
                    R.SendTarget => R.SendCall,
                    _ => key
                });
                if (graph.Control && key is C.ThrowCall or T.ErrorCall)
                {
                    var failure = new DirectOtpValue(
                        "DirectOtpControl.Raise",
                        new DirectOtpValue("context"),
                        FrameValue(location),
                        args[0],
                        new DirectOtpValue(key == C.ThrowCall ? "true" : "false")
                    );
                    if (tail)
                        code.Separate();
                    if (tail || discarded)
                        code.Line((tail ? "return " : "_ = ") + code.Render(failure) + ";");

                    return failure;
                }
                if (key == T.ExitCall)
                {
                    if (!tail)
                        throw Unsupported(call);
                    code.Arguments(
                        "throw DirectOtpTraversal.Exit(",
                        ["context", "Module", operation, Number(arity), Number(location), code.Render(args[0], 1)],
                        ");"
                    );

                    return new(string.Empty);
                }
                if (graph.Manager && key == M.Multiply && graph.IntegerScale(this.name, arity, expressions))
                    code.Arguments(
                        "DirectOtpManager.RequireFloat(",
                        ["context", code.Render(FrameValue(location), 1), code.Render(args[1])],
                        ");"
                    );
                bool retainCaller = tail && (graph.Manager && M.EtsBif(key) || graph.Library && key == L.LengthCall
                    || graph.Compiler && key is S.PrimitiveMapGet or DirectOtpCompilerNames.MapRemove
                    || graph.Module == DirectOtpUtilityNames.Environment && key == DirectOtpCompilerNames.MapSizeCall);
                imports.Add(key);
                invocation = new DirectOtpValue(
                    "context.Runtime.Modules.Call",
                    new DirectOtpValue("context"),
                    new DirectOtpValue(emitter.Atom(owner)),
                    new DirectOtpValue(emitter.Atom(operationName)),
                    arguments
                );
                if (retainCaller)
                {
                    code.Separate();
                    code.Line("using (" + Frame(location) + ".Enter(context))");
                    code.Begin();
                    code.Line("return await " + code.Render(invocation) + ";");
                    code.End();

                    return new(string.Empty);
                }
                break;
            default:
                throw Unsupported(call);
        }
        if (tail)
        {
            code.Separate();
            code.Line("return await " + code.Render(invocation) + ";");

            return new(string.Empty);
        }
        string result = discarded ? "_" : Fresh();
        if (inlined || ReferenceEquals(call, returnedCall))
        {
            code.Line((discarded ? "" : "Term ") + result + " = await " + code.Render(invocation) + ";");

            return new(result);
        }
        if (!discarded)
            code.Line("Term " + result + ";");
        bool recursive = graph.Compiler && iteration is null && !graph.Folded(name, arity)
            && target is [N.Literal, _, string self] && Same(self, args.Length);
        string continuation = recursive ? RecursiveFrame(location) : Frame(location);
        code.Line("using (" + continuation + ".Enter(context))");
        code.Begin();
        code.Line(result + " = await " + code.Render(invocation) + ";");
        code.End();

        return new(result);
    }

    private DirectOtpValue Comprehension(object[] expression)
    {
        if (graph.Compiler && expression[2] is object[] resultCall && resultCall is [N.Call, _, object[] localTarget, _]
            && localTarget is [N.Literal, _, _])
        {
            if (graph.Module is DirectOtpCallTypeNames.Module or DirectOtpUtilityNames.Versions)
                return ProjectList(expression);
            if (graph.Data && P.Each(resultCall[3]).Count() == 1)
                return CollectUnary(expression);

            return ProjectLocal(expression);
        }
        if (graph.Compiler)
            return ProjectList(expression);
        if (graph.Library && expression[2] is object[] output)
            return output is [N.Variable, _, _] ? FilterList(expression) : Product(expression);
        if (graph.Manager && P.Each(expression[3]).ToArray() is [object[] qualifier]
            && qualifier is [T.Generator, _, object[] left, _] && left is [N.List, _, _, _])
            return Iterate(expression, false);
        if (graph.Server && P.Each(expression[3]).ToArray() is [object[] source, ..]
            && source is [T.Generator, _, object[] pattern, object[] rows]
            && pattern is [N.Tuple, _, _] && rows is [N.Variable, _, _])
            return Iterate(expression, false);
        if (graph.Service && expression[2] is object[] transform && transform is [N.Call, _, object[] callee, _]
            && callee is [N.Remote, _, _, _])
            return Properties(expression);
        if (graph.Service && expression[2] is object[] bodyTuple && bodyTuple is [N.Tuple, _, _])
            return Iterate(expression, false);

        return CollectUnary(expression);
    }

    private DirectOtpValue CollectUnary(object[] expression, bool tail = false)
    {
        if (comprehension || expression is not [T.Comprehension, var position, object[] body, var generators]
            || P.Each(generators).ToArray() is not [object[] generator]
            || generator is not [T.Generator, _, object[] parameter, var list]
            || parameter is not [N.Variable, _, string variable] || variable == N.Ignored
            || body is not [N.Call, _, object[] target, var args] || target is not [N.Literal, _, string local]
            || P.Each(args).ToArray() is not [object[] argument] || argument is not [N.Variable, _, string item]
            || variable != item || Same(local, 1)
            || graph.Data && (variables.ContainsKey(variable) || graph.Folded(local, 1) || graph.InlineCallback(local, 1)))
            throw Unsupported(expression);
        comprehension = true;
        calls.Add(graph.Local(local, 1));
        calls.Add(T.ErrorCall);
        int location = SourceLine(position);
        string synthetic = emitter.Atom("-" + DirectOtpEmitter.Mfa(name, arity) + T.GeneratedSuffix);
        var input = Value(list);
        string result = tail ? string.Empty : Fresh();
        if (!tail)
        {
            code.Line("Term " + result + ";");
            code.Line("using (" + Frame(location) + ".Enter(context))");
            code.Begin();
        }
        else
            code.Separate();
        code.Arguments(
            (tail ? "return" : result + " =") + " await DirectOtpTraversal.Collect(",
            ["context", "Module", synthetic, Number(location), code.Render(input), DirectOtpEmitter.Method(local, 1)],
            ");"
        );
        if (!tail)
            code.End();

        return new(result);
    }
}
