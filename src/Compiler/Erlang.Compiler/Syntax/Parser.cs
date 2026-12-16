// Modified: try/maybe productions adapted to the existing Pratt AST from OTP-29.1.1 erl_parse.yrl.
using System.Globalization;
using System.Numerics;
using System.Text;

namespace Erlang.Compiler;

public sealed partial class Parser
{
    private readonly Dictionary<string, RecordDefinition> records = new(StringComparer.Ordinal);
    private readonly List<Token> tokens; private int position;

    private readonly string source;
    private readonly int[] sourceLineStarts;
    private readonly bool allowBeamOnLoad;
    private readonly Dictionary<Expr, Token> debugOperators = new(ReferenceEqualityComparer.Instance);
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Pattern.List, Expr.Binary> prefixPatterns = new();

    public Parser(string text, bool blockPrefix = false)
        : this(text, Lexer.Scan(text, blockPrefix))
    {
    }

    internal Parser(string text, List<Token> sourceTokens, bool allowBeamOnLoad = false)
    {
        source = text;
        this.allowBeamOnLoad = allowBeamOnLoad;
        sourceLineStarts = [0, .. text.Select((value, index) => (value, index)).Where(item => item.value == '\n').Select(item => item.index + 1)];
        tokens = sourceTokens;
    }

    internal Func<string, bool>? AdmitParseTransform { get; init; }
    internal bool HasDeferredParseTransform { get; private set; }

    internal RecordDefinition? FindDebugRecord(string name) => records.GetValueOrDefault(name);

    internal Token? FindDebugOperator(Expr expression) => debugOperators.GetValueOrDefault(expression);

    internal static Expr? DebugPrefixPattern(Pattern.List pattern) =>
        prefixPatterns.TryGetValue(pattern, out var expression) ? expression : null;

    internal Expr ParseDebugExpression(List<Token> expressionTokens)
    {
        var parser = new Parser(source, expressionTokens);
        foreach (var (name, definition) in records)
        {
            parser.records.Add(name, definition);
        }

        return parser.ParseExpression();
    }

    private Token Current => tokens[position];

    public int EndOffset => position == 0 ? 0 : tokens[position - 1].End;

    private bool SyntaxToken => Current.Kind is LexerTokenKinds.Keyword or LexerTokenKinds.Symbol;

    private bool Is(string value) => SyntaxToken && Current.Text == value;

    private bool Take(string value)
    {
        if (!Is(value))
            return false;
        position++;

        return true;
    }

    private bool TakeAtom(string value)
    {
        if (Current.Kind is not (LexerTokenKinds.Atom or LexerTokenKinds.QuotedAtom) || Current.Text != value)
            return false;
        position++;

        return true;
    }

    private Token Expect(string value)
    {
        if (!Is(value))
            throw Error(ParserDiagnostics.ExpectedToken(value, Current.Text));

        return tokens[position++];
    }

    private CompileException Error(string message) => new(CompilerDiagnosticCodes.Syntax, message, Current.Start);

    private void ExpectFormTerminator()
    {
        if (Current.Kind != LexerTokenKinds.FormTerminator)
            throw Error(ParserDiagnostics.ExpectedFormTerminator);
        position++;
    }

    private string Name()
    {
        if (Current.Kind is not (LexerTokenKinds.Atom or LexerTokenKinds.QuotedAtom))
            throw Error(ParserDiagnostics.ExpectedAtom);

        return tokens[position++].Text;
    }

    public Expr ParseExpression(bool requireEnd = true)
    {
        var e = Expression();
        if (requireEnd && Current.Kind != LexerTokenKinds.EndOfInput)
            throw Error(ParserDiagnostics.UnexpectedTrailingToken);

        return e;
    }

    public ModuleDefinition ParseModule()
    {
        string? module = null;
        var exports = new List<(string, int)>();
        var functions = new List<FunctionDefinition>();
        var attributes = new List<ModuleAttribute>();
        var documentation = new List<DocumentationSourceForm>();
        var typeForms = new List<ModuleAttribute>();
        List<(string Name, int Arity)>? declaredNifs = null;
        string? firstFunctionFile = null;
        string? onLoad = null;
        int onLoadOffset = 0;
        var callBindings = new SourceCallBindingBuilder(AdmitParseTransform);
        while (Current.Kind != LexerTokenKinds.EndOfInput)
        {
            if (Take(ErlangSyntaxTokens.AttributeIntroducer))
            {
                string attr = Name();
                if (IsTypeDefinition(attr) || attr is "spec" or "callback" or ModuleAttributeNames.ExportType or "optional_callbacks")
                {
                    var typeForm = new ModuleAttribute(attr, ReadTypeForm(attr));
                    typeForms.Add(typeForm);
                    if (attr == "nominal")
                    {
                        attributes.Add(typeForm);
                    }
                    ExpectFormTerminator();
                    continue;
                }
                if (attr is ModuleAttributeNames.Doc or ModuleAttributeNames.ModuleDoc)
                {
                    documentation.Add(ReadDocumentationForm(attr));
                    continue;
                }
                if (attr == ModuleAttributeNames.Record && (Is(ErlangSyntaxTokens.MapPrefix) || Is(ErlangSyntaxTokens.OpenParenthesis) && tokens[position + 1].Text == ErlangSyntaxTokens.MapPrefix))
                {
                    NativeDeclaration();
                    continue;
                }
                Expect(ErlangSyntaxTokens.OpenParenthesis);
                if (attr is NativeRecordAttributeNames.Export or NativeRecordAttributeNames.Import)
                {
                    NativeRecordAttribute(attr);
                    continue;
                }
                if (attr == ModuleAttributeNames.Module)
                {
                    module = Name();
                    parsingModule = module;
                    Expect(ErlangSyntaxTokens.CloseParenthesis);
                    ExpectFormTerminator();
                }
                else if (attr == ModuleAttributeNames.Export)
                {
                    Expect(ErlangSyntaxTokens.OpenList);
                    if (!Take(ErlangSyntaxTokens.CloseList))
                    {
                        do
                        {
                            string name = Name();
                            Expect(ErlangSyntaxTokens.AritySeparator);
                            if (Current.Kind != LexerTokenKinds.Integer)
                                throw Error(ParserDiagnostics.ExpectedArity);
                            int arity = int.Parse(tokens[position++].Text, CultureInfo.InvariantCulture);
                            exports.Add((name, arity));
                        } while (Take(ErlangSyntaxTokens.Comma));
                        Expect(ErlangSyntaxTokens.CloseList);
                    }
                    Expect(ErlangSyntaxTokens.CloseParenthesis);
                    ExpectFormTerminator();
                }
                else if (attr == ModuleAttributeNames.OnLoad && allowBeamOnLoad)
                {
                    onLoadOffset = Current.Start;
                    Term declaration = AttributeLiteral.Normalize(Expression(), onLoadOffset);
                    Expect(ErlangSyntaxTokens.CloseParenthesis);
                    ExpectFormTerminator();
                    if (onLoad is not null || declaration is not TupleTerm { Items: [Atom target, Integer arity] }
                        || !arity.Value.IsZero)
                    {
                        throw new CompileException(CompilerDiagnosticCodes.FunctionDefinition, OnLoadDeclarationDiagnostics.Invalid, onLoadOffset);
                    }

                    onLoad = target.Name;
                }
                else if (attr == ModuleAttributeNames.Nifs)
                {
                    int offset = Current.Start;
                    Term declaration = AttributeLiteral.Normalize(Expression(), offset);
                    Expect(ErlangSyntaxTokens.CloseParenthesis);
                    ExpectFormTerminator();
                    declaredNifs ??= [];
                    declaredNifs.AddRange(NifDeclarationSyntax.Read(declaration, offset));
                }
                else if (attr == SourceCallBindingNames.Import)
                {
                    int offset = Current.Start;
                    var (importedModule, signatures) = ReadImportArguments();
                    callBindings.Import(importedModule, signatures, offset);
                }
                else if (attr == ModuleAttributeNames.Compile)
                {
                    int offset = Current.Start;
                    Term option = AttributeLiteral.Normalize(Expression(), offset);
                    Expect(ErlangSyntaxTokens.CloseParenthesis);
                    ExpectFormTerminator();
                    callBindings.Compile(option, offset);
                }
                else if (attr == ModuleAttributeNames.Record)
                {
                    string name = Name();
                    if (records.ContainsKey(name) || nativeRecords.ContainsKey(name))
                        throw RecordError(RecordDiagnostics.DuplicateRecord(name));
                    Expect(ErlangSyntaxTokens.Comma);
                    Expect(ErlangSyntaxTokens.OpenTuple);
                    var fields = new List<RecordField>();
                    if (!Take(ErlangSyntaxTokens.CloseTuple))
                    {
                        do
                        {
                            string field = Name();
                            if (fields.Any(value => value.Name == field))
                                throw RecordError(RecordDiagnostics.DuplicateField(field));
                            Expr value = Take(ErlangOperators.Match) ? Expression() : new Expr.Literal(Term.A(RecordAtoms.Undefined));
                            if (Take(NativeRecordTypeTokens.Annotation))
                            {
                                typeForms.Add(new ModuleAttribute(
                                    ModuleAttributeNames.Record,
                                    Term.Tuple(Term.A(name), Term.A(field), ReadType())
                                ));
                            }
                            Semantics.Validate(value);
                            fields.Add(new(field, value));
                        } while (Take(ErlangSyntaxTokens.Comma));
                        Expect(ErlangSyntaxTokens.CloseTuple);
                    }
                    Expect(ErlangSyntaxTokens.CloseParenthesis);
                    ExpectFormTerminator();
                    records.Add(name, new(name, fields));
                }
                else if (!AttributeControls.IsReserved(attr))
                {
                    int offset = Current.Start;
                    Term value = AttributeLiteral.Normalize(Expression(), offset);
                    Expect(ErlangSyntaxTokens.CloseParenthesis);
                    ExpectFormTerminator();
                    attributes.Add(new ModuleAttribute(attr, value));
                }
                else
                    throw new CompileException(CompilerDiagnosticCodes.UnsupportedSyntax, ParserDiagnostics.UnsupportedAttribute(attr), Current.Start);
                continue;
            }
            if (functions.Count == 0)
            {
                firstFunctionFile = Current.PreprocessorFile;
            }

            string fname = Name();
            Expect(ErlangSyntaxTokens.OpenParenthesis);
            var patterns = PatternArguments();
            var clauses = new List<Clause>();
            int count = patterns.Count;
            clauses.Add(ParseClause(patterns));
            while (Take(ErlangSyntaxTokens.Semicolon))
            {
                if (Name() != fname)
                    throw Error(ParserDiagnostics.ClauseNameMismatch);
                Expect(ErlangSyntaxTokens.OpenParenthesis);
                patterns = PatternArguments();
                if (patterns.Count != count)
                    throw Error(ParserDiagnostics.ClauseArityMismatch);
                clauses.Add(ParseClause(patterns));
            }
            ExpectFormTerminator();
            functions.Add(new(fname, count, clauses));
        }
        if (module is null)
            throw Error(ParserDiagnostics.MissingModuleAttribute);
        (string Name, int Arity)[] eunitExports = [];
        bool generatedEunitTest = false;
        if (callBindings.EunitAutoExportCount != 0)
        {
            eunitExports = functions.Where(EunitAutoExport.IsExported)
                .Select(function => (function.Name, function.Arity)).Distinct()
                .OrderBy(signature => Term.Tuple(Term.A(signature.Name), Term.I(signature.Arity)))
                .ToArray();
            exports.AddRange(eunitExports.Where(signature => !exports.Contains(signature)).ToArray());
            generatedEunitTest = !functions.Any(function => function is { Name: EunitAutoExport.Test, Arity: 0 });
            if (generatedEunitTest)
            {
                if (!exports.Contains((EunitAutoExport.Test, 0)))
                {
                    exports.Add((EunitAutoExport.Test, 0));
                }
                functions.Add(EunitAutoExport.Wrapper(module));
            }
        }

        if (callBindings.HasMatchSpecTransform)
        {
            for (int index = 0; index < functions.Count; index++)
            {
                functions[index] = MatchSpecSourceTransform.Apply(functions[index]);
            }
        }

        IReadOnlyList<int> diameterAccessorLines = [];
        if (callBindings.HasDiameterRecordTransform)
        {
            var accessors = DiameterRecordSourceTransform.Generate(attributes, records, firstFunctionFile);
            functions.InsertRange(0, accessors.Select(entry => entry.Function));
            exports.AddRange(accessors.Select(entry => (entry.Function.Name, entry.Function.Arity)));
            diameterAccessorLines = accessors.Select(entry => entry.Line).ToArray();
        }

        if (onLoad is not null && !functions.Any(function => function.Name == onLoad && function.Arity == 0))
        {
            throw new CompileException(CompilerDiagnosticCodes.FunctionDefinition, OnLoadDeclarationDiagnostics.Undefined(onLoad), onLoadOffset);
        }

        var result = new ModuleDefinition(
            module,
            exports,
            functions,
            attributes
        )
        {
            DeclaredNifs = declaredNifs,
            OnLoadFunction = onLoad,
            EunitExports = eunitExports,
            DiameterAccessorLines = diameterAccessorLines,
            HasResolvedDiameterRecordTransform = callBindings.HasDiameterRecordTransform,
            EunitAutoExportCount = callBindings.EunitAutoExportCount,
            HasGeneratedEunitTest = generatedEunitTest,
            Documentation = documentation.AsReadOnly(),
            TypeForms = typeForms.AsReadOnly(),
            HasOtherCompileOptions = callBindings.HasOtherCompileOptions,
            DisableModuleOptimization = callBindings.DisableModuleOptimization,
            DisableReceiveOptimization = callBindings.DisableReceiveOptimization,
            LegacyBeamTables = callBindings.LegacyBeamTables,
            InlineTargets = callBindings.InlineTargets,
            AutomaticInlining = callBindings.AutomaticInlining,
            AutomaticInliningDisabled = callBindings.AutomaticInliningDisabled,
            AutomaticInlineSize = callBindings.AutomaticInlineSize,
            ScannedAtomNames = Array.AsReadOnly(tokens
                .Where(token => token.Kind is LexerTokenKinds.Atom or LexerTokenKinds.QuotedAtom or LexerTokenKinds.Variable or LexerTokenKinds.Keyword)
                .Select(token => token.Text).Distinct(StringComparer.Ordinal).ToArray()),
            CallBindings = callBindings.Build(),
            NativeRecords = Array.AsReadOnly(nativeRecords.Values.Select(definition => new NativeRecordDefinition(
                definition.Name,
                exportedRecords.Contains(definition.Name),
                definition.Fields,
                definition.FieldTypes
            )).ToArray())
        };
        foreach (var name in exportedRecords)
        {
            if (!nativeRecords.ContainsKey(name))
                throw RecordError(records.ContainsKey(name) ? NativeRecordDiagnostics.TupleExport : NativeRecordDiagnostics.Undefined(name));
        }
        HasDeferredParseTransform = callBindings.HasDeferredParseTransform;
        ComprehensionSourceBindings.Bind(result);
        SourceContinuationBindings.Bind(result);
        Semantics.Validate(result);

        return result;
    }

    private List<Pattern> PatternArguments()
    {
        var args = new List<Pattern>();
        if (!Take(ErlangSyntaxTokens.CloseParenthesis))
        {
            do
            {
                args.Add(ToPattern(Expression()));
            } while (Take(ErlangSyntaxTokens.Comma));
            Expect(ErlangSyntaxTokens.CloseParenthesis);
        }

        return args;
    }

    private Clause ParseClause(IReadOnlyList<Pattern> patterns)
    {
        Expr? guard = null;
        if (Take(ErlangKeywords.When))
            guard = Guard();
        Expect(ErlangSyntaxTokens.FunctionArrow);

        return new(patterns, guard, Body());
    }

    private Expr Guard()
    {
        var alternatives = new List<Expr>();
        do
        {
            Expr conjunction = Expression();
            while (Take(ErlangSyntaxTokens.Comma))
                conjunction = new Expr.Binary(ErlangOperators.AndAlso, conjunction, Expression());
            alternatives.Add(conjunction);
        } while (Take(ErlangSyntaxTokens.Semicolon));

        return alternatives.Count == 1 ? alternatives[0] : new Expr.GuardAlternatives(alternatives);
    }

    private Expr Body()
    {
        var body = new List<Expr> { Expression() };
        while (Take(ErlangSyntaxTokens.Comma))
            body.Add(Expression());

        return body.Count == 1 ? body[0] : new Expr.Sequence(body);
    }

    private List<Clause> Clauses()
    {
        var result = new List<Clause>();
        if (Is(ErlangKeywords.End) || Is(ErlangKeywords.After))
            return result;
        do
        {
            result.Add(ParseClause([ToPattern(Expression())]));
        } while (Take(ErlangSyntaxTokens.Semicolon));

        return result;
    }

    internal static int Precedence(string op) => op switch
    {
        ErlangOperators.Match or ErlangOperators.Send => OperatorPrecedence.MatchAndSend,
        ErlangOperators.OrElse => OperatorPrecedence.OrElse,
        ErlangOperators.AndAlso => OperatorPrecedence.AndAlso,
        ErlangOperators.NumericEqual or ErlangOperators.NumericNotEqual or ErlangOperators.ExactEqual or ErlangOperators.ExactNotEqual or ErlangOperators.Less or ErlangOperators.Greater or ErlangOperators.LessOrEqual or ErlangOperators.GreaterOrEqual => OperatorPrecedence.Comparison,
        ErlangOperators.Append or ErlangOperators.SubtractList => OperatorPrecedence.List,
        ErlangOperators.Plus or ErlangOperators.Minus or ErlangOperators.BitwiseOr or ErlangOperators.BitwiseXor or ErlangOperators.ShiftLeft or ErlangOperators.ShiftRight or ErlangOperators.Or or ErlangOperators.Xor => OperatorPrecedence.Additive,
        ErlangOperators.Multiply or ErlangOperators.Divide or ErlangOperators.IntegerDivide or ErlangOperators.Remainder or ErlangOperators.BitwiseAnd or ErlangOperators.And => OperatorPrecedence.Multiplicative,
        _ => OperatorPrecedence.None
    };

    private Expr Expression(int minimum = 1, bool stopQualifier = false)
    {
        int leftStart = position;
        Expr left = Primary(stopQualifier: stopQualifier);
        while (true)
        {
            int p = SyntaxToken ? Precedence(Current.Text) : 0;
            if (p < minimum || p == 0)
                break;
            Token operatorToken = tokens[position++];
            string op = operatorToken.Text;
            int operatorLineIndex = Array.BinarySearch(sourceLineStarts, operatorToken.Start);
            int operatorLine = operatorLineIndex >= 0 ? operatorLineIndex + 1 : ~operatorLineIndex;
            if (operatorToken.HasExplicitFileLocation)
            {
                operatorLine = operatorToken.PreprocessorLine;
            }
            var right = Expression(
                op is ErlangOperators.Match or ErlangOperators.Send or ErlangOperators.Append or ErlangOperators.SubtractList or ErlangOperators.AndAlso or ErlangOperators.OrElse ? p : p + 1,
                stopQualifier
            );
            left = op == ErlangOperators.Match
                ? ReadAnnotatedMatch(left, right, leftStart)
                : new Expr.Binary(op, left, right)
                {
                    SourceLine = operatorLine,
                    PreprocessorLine = operatorToken.PreprocessorLine,
                    PreprocessorFile = operatorToken.PreprocessorFile
                };
            if (allowBeamOnLoad)
            {
                debugOperators.Add(left, operatorToken);
            }
            if (p == OperatorPrecedence.Comparison && SyntaxToken && Precedence(Current.Text) == OperatorPrecedence.Comparison)
                throw Error(ParserDiagnostics.ChainedComparison);
        }

        return left;
    }

    private Expr.Match ReadAnnotatedMatch(Expr left, Expr right, int first)
    {
        // erl_parse annotates '=' with first_anno of the pattern. Grouping
        // parentheses are not part of that annotation.
        while (tokens[first] is { Kind: LexerTokenKinds.Symbol, Text: ErlangSyntaxTokens.OpenParenthesis })
        {
            first++;
        }

        Token token = tokens[first];
        int index = Array.BinarySearch(sourceLineStarts, token.Start);
        int line = index >= 0 ? index + 1 : ~index;

        return new(ToPattern(left), right)
        {
            SourceLine = token.PreprocessorLine == 0 ? line : token.PreprocessorLine,
            PreprocessorFile = token.PreprocessorFile
        };
    }

    private Expr Primary(bool bitSegment = false, bool stopQualifier = false)
    {
        Token sourceToken = Current;
        int sourceStart = sourceToken.Start;
        Expr result = PrimaryValue(bitSegment, stopQualifier);
        int endOfValue = position;
        while (true)
        {
            if (bitSegment)
                break;
            if (Take(ErlangSyntaxTokens.MapPrefix))
            {
                Token postfix = tokens[position - 1];
                result = Is(ErlangSyntaxTokens.OpenTuple) ? ParseMap(result, postfix) : ParseRecord(result);
                if (allowBeamOnLoad)
                {
                    debugOperators.Add(result, postfix);
                }
            }
            else if (!stopQualifier && Take(ErlangSyntaxTokens.ModuleQualifier))
            {
                result = ReadRemoteCall(result);
            }
            else if (Take(ErlangSyntaxTokens.OpenParenthesis))
            {
                Token postfix = tokens[position - 1];
                var args = Arguments();
                result = result is Expr.Literal { Value: Atom fn } ? fn.Name == RecordAtoms.RecordInfo ? RecordInfo(args) : RecordPredicateCall(null, fn.Name, args) : new Expr.Apply(result, args);
                if (allowBeamOnLoad && result is Expr.Apply)
                {
                    debugOperators.Add(result, postfix);
                }
            }
            else
                break;
        }

        int sourceLine = Array.BinarySearch(sourceLineStarts, sourceStart);
        sourceLine = sourceLine >= 0 ? sourceLine + 1 : ~sourceLine;

        return result switch
        {
            Expr.Call call when call.SourceLine == 0 && (position != endOfValue || sourceToken.Text != ErlangKeywords.Fun) => call with
            {
                SourceLine = sourceToken.PreprocessorLine == 0 ? sourceLine : sourceToken.PreprocessorLine,
                PreprocessorFile = sourceToken.PreprocessorFile
            },
            Expr.Apply apply when apply.SourceLine == 0 => LocateApply(apply, sourceToken.HasExplicitFileLocation
                ? sourceToken.PreprocessorLine : sourceLine),
            _ => result
        };
    }

    private Expr.Apply LocateApply(Expr.Apply apply, int sourceLine)
    {
        var located = apply with { SourceLine = sourceLine };
        if (debugOperators.Remove(apply, out Token? postfix))
        {
            debugOperators.Add(located, postfix);
        }

        return located;
    }

    private Expr PrimaryValue(bool bitSegment, bool stopQualifier)
    {
        Token sourceToken = Current;
        int sourceStart = sourceToken.Start;
        Expr result;
        if (Take(ErlangKeywords.Maybe))
        {
            if (Is(ErlangKeywords.Else) || Is(ErlangKeywords.End))
                throw Error(ParserDiagnostics.EmptyMaybe);
            var items = new List<Expr>();
            do
            {
                var item = Expression();
                if (Take(ErlangSyntaxTokens.ConditionalMatch))
                    item = new Expr.MaybeMatch(ToPattern(item), Expression());
                items.Add(item);
            } while (Take(ErlangSyntaxTokens.Comma));
            var clauses = new List<Clause>();
            if (Take(ErlangKeywords.Else))
            {
                if (Is(ErlangKeywords.End))
                    throw Error(ParserDiagnostics.EmptyMaybeElse);
                clauses = Clauses();
            }
            Expect(ErlangKeywords.End);

            int maybeLine = Array.BinarySearch(sourceLineStarts, sourceStart);

            return new Expr.Maybe(items, clauses)
            {
                SourceLine = sourceToken.PreprocessorLine != 0 ? sourceToken.PreprocessorLine
                    : maybeLine >= 0 ? maybeLine + 1 : ~maybeLine,
                PreprocessorFile = sourceToken.PreprocessorFile
            };
        }
        if (Take(ErlangKeywords.Try))
        {
            var body = Body();
            var clauses = new List<Clause>();
            if (Take(ErlangKeywords.Of))
            {
                if (Is(ErlangKeywords.Catch) || Is(ErlangKeywords.After) || Is(ErlangKeywords.End))
                    throw Error(ParserDiagnostics.EmptyTryOf);
                clauses = Clauses();
            }
            var catches = new List<Clause>();
            if (Take(ErlangKeywords.Catch))
            {
                do
                {
                    var first = ToPattern(Expression(stopQualifier: true));
                    Pattern exceptionClass = new Pattern.Literal(Term.A(ErlangExceptionClasses.Throw));
                    Pattern reason = first;
                    Pattern stack = new Pattern.Variable(VariableScopeNames.Wildcard);
                    if (Take(ErlangSyntaxTokens.ModuleQualifier))
                    {
                        if (first is not (Pattern.Variable or Pattern.Literal { Value: Atom }))
                            throw Error(ParserDiagnostics.InvalidExceptionClass);
                        exceptionClass = first;
                        reason = ToPattern(Expression(stopQualifier: true));
                        if (Take(ErlangSyntaxTokens.ModuleQualifier))
                        {
                            if (Current.Kind != LexerTokenKinds.Variable)
                                throw Error(ParserDiagnostics.ExpectedStackVariable);
                            stack = new Pattern.Variable(tokens[position++].Text);
                        }
                    }
                    catches.Add(ParseClause([new Pattern.Tuple([exceptionClass, reason, stack])]));
                } while (Take(ErlangSyntaxTokens.Semicolon));
            }
            Expr? after = null;
            if (Take(ErlangKeywords.After))
                after = Body();
            if (catches.Count == 0 && after is null)
                throw Error(ParserDiagnostics.TryNeedsHandler);
            Expect(ErlangKeywords.End);

            int tryLine = Array.BinarySearch(sourceLineStarts, sourceStart);

            return new Expr.Try(
                body,
                clauses,
                catches,
                after
            )
            {
                SourceLine = sourceToken.PreprocessorLine != 0 ? sourceToken.PreprocessorLine
                    : tryLine >= 0 ? tryLine + 1 : ~tryLine,
                PreprocessorFile = sourceToken.PreprocessorFile
            };
        }
        if (Take(ErlangKeywords.Catch))
            return new Expr.Catch(Expression());
        if (Take(ErlangKeywords.Begin))
        {
            if (Is(ErlangKeywords.End))
                throw Error(ParserDiagnostics.EmptyBlock);
            var body = Body();
            Expect(ErlangKeywords.End);

            return new Expr.Block(body);
        }
        if (Take(ErlangKeywords.If))
        {
            if (Is(ErlangKeywords.End))
                throw Error(ParserDiagnostics.EmptyIf);
            var clauses = new List<Clause>();
            do
            {
                var guard = Guard();
                Expect(ErlangSyntaxTokens.FunctionArrow);
                clauses.Add(new Clause([], guard, Body()));
            } while (Take(ErlangSyntaxTokens.Semicolon));
            Expect(ErlangKeywords.End);

            int ifLine = Array.BinarySearch(sourceLineStarts, sourceStart);

            return new Expr.If(clauses)
            {
                SourceLine = sourceToken.PreprocessorLine != 0 ? sourceToken.PreprocessorLine
                    : ifLine >= 0 ? ifLine + 1 : ~ifLine,
                PreprocessorFile = sourceToken.PreprocessorFile
            };
        }
        if (Take(ErlangKeywords.Receive))
        {
            var clauses = Clauses();
            Expr? timeout = null, after = null;
            if (Take(ErlangKeywords.After))
            {
                timeout = Expression();
                Expect(ErlangSyntaxTokens.FunctionArrow);
                after = Body();
            }
            Expect(ErlangKeywords.End);

            return new Expr.Receive(clauses, timeout, after);
        }
        if (Take(ErlangKeywords.Case))
        {
            var value = Expression();
            Expect(ErlangKeywords.Of);
            var clauses = Clauses();
            if (clauses.Count == 0)
                throw Error(ParserDiagnostics.EmptyCase);
            Expect(ErlangKeywords.End);

            int caseLine = Array.BinarySearch(sourceLineStarts, sourceStart);

            return new Expr.Case(value, clauses)
            {
                SourceLine = sourceToken.PreprocessorLine != 0 ? sourceToken.PreprocessorLine
                    : caseLine >= 0 ? caseLine + 1 : ~caseLine,
                PreprocessorFile = sourceToken.PreprocessorFile
            };
        }
        if (Take(ErlangKeywords.Fun))
        {
            if (Current.Kind is LexerTokenKinds.Atom or LexerTokenKinds.QuotedAtom
                || Current.Kind == LexerTokenKinds.Variable
                    && tokens[position + 1] is { Kind: LexerTokenKinds.Symbol, Text: ErlangSyntaxTokens.ModuleQualifier })
            {
                Expr name = ReadFunName();
                if (Take(ErlangSyntaxTokens.ModuleQualifier))
                {
                    Expr function = ReadFunName();
                    Expect(ErlangSyntaxTokens.AritySeparator);
                    Expr arity = Current.Kind == LexerTokenKinds.Variable
                        ? new Expr.Variable(tokens[position++].Text)
                        : new Expr.Literal(Term.I(ReadFunArity()));
                    var call = new Expr.Call(
                        ErlangModuleNames.Module,
                        FunctionReferenceLoweringNames.MakeFunction,
                        [name, function, arity]
                    );

                    if (name is Expr.Variable || function is Expr.Variable || arity is Expr.Variable)
                    {
                        int line = Array.BinarySearch(sourceLineStarts, sourceStart);

                        return call with
                        {
                            SourceLine = sourceToken.PreprocessorLine != 0 ? sourceToken.PreprocessorLine
                                : line >= 0 ? line + 1 : ~line,
                            PreprocessorFile = sourceToken.PreprocessorFile
                        };
                    }

                    return call;
                }

                Expect(ErlangSyntaxTokens.AritySeparator);

                return new Expr.FunctionReference(((Atom)((Expr.Literal)name).Value).Name, ReadFunArity());
            }
            var clauses = new List<Clause>();
            string? selfName = Current.Kind == LexerTokenKinds.Variable ? Current.Text : null;
            do
            {
                if (selfName is not null)
                {
                    if (Current.Kind != LexerTokenKinds.Variable || Current.Text != selfName)
                    {
                        throw Error(ParserDiagnostics.NamedFunHeadMismatch);
                    }
                    position++;
                }
                Expect(ErlangSyntaxTokens.OpenParenthesis);
                clauses.Add(ParseClause(PatternArguments()));
            } while (Take(ErlangSyntaxTokens.Semicolon));
            Expect(ErlangKeywords.End);

            int funLine = Array.BinarySearch(sourceLineStarts, sourceStart);

            return new Expr.Fun(clauses)
            {
                SelfName = selfName == VariableScopeNames.Wildcard ? null : selfName,
                DeclarationLine = sourceToken.PreprocessorLine != 0 ? sourceToken.PreprocessorLine
                    : funLine >= 0 ? funLine + 1 : ~funLine,
                DeclarationFile = sourceToken.PreprocessorFile
            };
        }
        if (SyntaxToken && Current.Text is ErlangOperators.Plus or ErlangOperators.Minus or ErlangOperators.Not or ErlangOperators.BitwiseNot)
        {
            Token operatorToken = tokens[position++];
            string op = operatorToken.Text;
            int operatorLineIndex = Array.BinarySearch(sourceLineStarts, operatorToken.Start);
            int operatorLine = operatorLineIndex >= 0 ? operatorLineIndex + 1 : ~operatorLineIndex;
            if (operatorToken.HasExplicitFileLocation)
            {
                operatorLine = operatorToken.PreprocessorLine;
            }

            return new Expr.Unary(op, bitSegment ? Primary(true) : Expression(OperatorPrecedence.Prefix, stopQualifier)) { SourceLine = operatorLine };
        }
        if (Take(ErlangSyntaxTokens.OpenParenthesis))
        {
            result = Expression();
            Expect(ErlangSyntaxTokens.CloseParenthesis);
        }
        else if (Take(ErlangSyntaxTokens.BinaryOpen))
            result = ParseBits();
        else if (Take(ErlangSyntaxTokens.MapPrefix))
            result = Is(ErlangSyntaxTokens.OpenTuple) ? ParseMap(null, sourceToken) : ParseRecord(null);
        else if (Take(ErlangSyntaxTokens.OpenTuple))
        {
            var items = new List<Expr>();
            if (!Take(ErlangSyntaxTokens.CloseTuple))
            {
                do
                {
                    items.Add(Expression());
                } while (Take(ErlangSyntaxTokens.Comma));
                Expect(ErlangSyntaxTokens.CloseTuple);
            }
            result = new Expr.Tuple(items);
        }
        else if (Take(ErlangSyntaxTokens.OpenList))
        {
            var items = new List<Expr>();
            Expr? tail = null;
            if (!Take(ErlangSyntaxTokens.CloseList))
            {
                do
                {
                    items.Add(Expression());
                } while (Take(ErlangSyntaxTokens.Comma));
                if (Take(ErlangSyntaxTokens.ComprehensionSeparator))
                {
                    var qualifiers = ComprehensionQualifiers(ErlangSyntaxTokens.CloseList);

                    int lineIndex = Array.BinarySearch(sourceLineStarts, sourceStart);
                    int line = lineIndex >= 0 ? lineIndex + 1 : ~lineIndex;

                    return new Expr.ListComprehension(items, qualifiers)
                    {
                        Source = new ComprehensionSource(line, sourceStart),
                        PreprocessorLine = sourceToken.PreprocessorLine,
                        PreprocessorFile = sourceToken.PreprocessorFile
                    };
                }
                if (Take(ErlangSyntaxTokens.ListTail))
                    tail = Expression();
                Expect(ErlangSyntaxTokens.CloseList);
            }
            result = new Expr.List(items, tail);
        }
        else
        {
            var token = Current;
            if (token.Kind != LexerTokenKinds.String)
            {
                position++;
            }
            result = token.Kind switch
            {
                LexerTokenKinds.Integer => new Expr.Literal(new Integer(BigInteger.Parse(token.Text, CultureInfo.InvariantCulture)))
                {
                    IsCharacterLiteral = token.IsCharacterLiteral
                },
                LexerTokenKinds.Float => new Expr.Literal(new FloatTerm(double.Parse(token.Text, CultureInfo.InvariantCulture))),
                LexerTokenKinds.String => ReadStringLiteral(),
                LexerTokenKinds.BinaryString => new Expr.Literal(new BitString(Encoding.UTF8.GetBytes(token.Text))),
                LexerTokenKinds.Variable => new Expr.Variable(token.Text),
                LexerTokenKinds.Atom or LexerTokenKinds.QuotedAtom => new Expr.Literal(Term.A(token.Text)),
                _ => throw new CompileException(CompilerDiagnosticCodes.UnsupportedSyntax, ParserDiagnostics.UnsupportedExpression(token.Text), token.Start)
            };
        }

        return result;
    }

    private Expr.Literal ReadStringLiteral()
    {
        string text = StringLiteralTokens.Read(tokens, ref position);

        return new(Term.String(text)) { IsEmptyStringLiteral = preserveDocumentationStringLiterals && text.Length == 0 };
    }

    private Expr ReadFunName() => Current.Kind == LexerTokenKinds.Variable
        ? new Expr.Variable(tokens[position++].Text)
        : new Expr.Literal(Term.A(Name()));

    private int ReadFunArity()
    {
        if (Current.Kind != LexerTokenKinds.Integer || !int.TryParse(
            Current.Text,
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out int arity
        ))
        {
            throw Error(ParserDiagnostics.ExpectedArity);
        }

        position++;

        return arity;
    }

    private IReadOnlyList<ComprehensionQualifier> ComprehensionQualifiers(string close)
    {
        var qualifiers = new List<ComprehensionQualifier>();
        do
        {
            var qualifier = ComprehensionQualifier();
            if (Take(ErlangSyntaxTokens.ZipGeneratorSeparator))
            {
                var group = new List<ComprehensionQualifier> { qualifier };
                do
                {
                    group.Add(ComprehensionQualifier());
                } while (Take(ErlangSyntaxTokens.ZipGeneratorSeparator));
                if (group.Any(generator => ComprehensionGenerator.From(generator) is null))
                    throw Error(ParserDiagnostics.IllegalZipGenerator);
                qualifier = new ComprehensionQualifier.Zip(group) { SourceLine = group[0].SourceLine };
            }
            qualifiers.Add(qualifier);
        } while (Take(ErlangSyntaxTokens.Comma));
        Expect(close);

        return qualifiers;
    }

    private ComprehensionQualifier ComprehensionQualifier()
    {
        int offset = Current.Start;
        int lineIndex = Array.BinarySearch(sourceLineStarts, offset);
        int qualifierLine = lineIndex >= 0 ? lineIndex + 1 : ~lineIndex;
        var qualifier = Expression();
        if (Take(ErlangSyntaxTokens.MapExactField))
        {
            var value = Expression();
            bool strictMap = Take(ErlangSyntaxTokens.StrictListGenerator);
            if (!strictMap)
                Expect(ErlangSyntaxTokens.ListGenerator);

            return new ComprehensionQualifier.MapGenerator(ToPattern(new Expr.Tuple([qualifier, value])), Expression(), strictMap) { SourceLine = qualifierLine };
        }
        bool strictBinary = Take(ErlangSyntaxTokens.StrictBinaryGenerator);
        if (strictBinary || Take(ErlangSyntaxTokens.BinaryGenerator))
        {
            if (qualifier is not Expr.Bits bits)
                throw Error(ParserDiagnostics.BinaryGeneratorPattern);
            var pattern = BitPattern.FromExpression(bits);
            if (pattern.Segments.Count == 0)
                throw Error(BitPatternDiagnostics.EmptyGeneratorPattern);
            if (pattern.Segments.Any(s => s.Specification.Type == BitSegmentTypes.Binary && (s.Specification.Size is null || s.Specification.Size is Expr.Literal { Value: Atom { Name: BitSizeAtoms.All } })))
                throw new CompileException(CompilerDiagnosticCodes.InvalidPattern, BitPatternDiagnostics.UnsizedGeneratorField, 0);

            return new ComprehensionQualifier.BinaryGenerator(pattern, Expression(), strictBinary) { SourceLine = qualifierLine };
        }
        var generatorToken = Current;
        bool strict = Take(ErlangSyntaxTokens.StrictListGenerator);
        if (strict || Take(ErlangSyntaxTokens.ListGenerator))
        {
            int generatorIndex = Array.BinarySearch(sourceLineStarts, generatorToken.Start);
            int generatorLine = generatorIndex >= 0 ? generatorIndex + 1 : ~generatorIndex;
            int inputPosition = position;
            while (tokens[inputPosition] is { Kind: LexerTokenKinds.Symbol, Text: ErlangSyntaxTokens.OpenParenthesis })
            {
                inputPosition++;
            }

            var inputToken = tokens[inputPosition];
            int inputIndex = Array.BinarySearch(sourceLineStarts, inputToken.Start);
            int inputLine = inputIndex >= 0 ? inputIndex + 1 : ~inputIndex;

            return new ComprehensionQualifier.Generator(ToPattern(qualifier), Expression(), strict)
            {
                SourceLine = qualifierLine,
                GeneratorLine = generatorToken.PreprocessorLine == 0 ? generatorLine : generatorToken.PreprocessorLine,
                GeneratorFile = generatorToken.PreprocessorFile,
                InputLine = inputToken.PreprocessorLine == 0 ? inputLine : inputToken.PreprocessorLine,
                InputFile = inputToken.PreprocessorFile
            };
        }
        if (qualifier is Expr.Match)
            throw Error(ParserDiagnostics.ComprehensionAssignment);

        return new ComprehensionQualifier.Filter(qualifier) { SourceLine = qualifierLine };
    }

    private Expr ParseBits()
    {
        Token open = tokens[position - 1];
        int lineIndex = Array.BinarySearch(sourceLineStarts, open.Start);
        int sourceLine = lineIndex >= 0 ? lineIndex + 1 : ~lineIndex;
        var segments = new List<BitSegment>();

        Expr.Bits Finish() => new(segments)
        {
            SourceLine = sourceLine,
            PreprocessorLine = open.PreprocessorLine,
            PreprocessorFile = open.PreprocessorFile
        };

        if (Take(ErlangSyntaxTokens.BinaryClose))
            return Finish();
        do
        {
            var value = Primary(true);
            if (segments.Count == 0 && Take(ErlangSyntaxTokens.ComprehensionSeparator))
                return new Expr.BinaryComprehension(value, ComprehensionQualifiers(ErlangSyntaxTokens.BinaryClose));
            Expr? size = null;
            if (Take(BitSyntaxTokens.SizeSeparator))
            {
                if (SyntaxToken && Current.Text is ErlangOperators.Plus or ErlangOperators.Minus or ErlangOperators.Not or ErlangOperators.BitwiseNot)
                    throw Error(ParserDiagnostics.UnaryBitSize);
                size = Primary(true);
            }
            string type = BitSegmentTypes.Integer, endian = BitByteOrders.Big;
            int? unit = null;
            bool signed = false;
            var categories = new Dictionary<string, string>();

            void Merge(string category, string setting)
            {
                if (categories.TryGetValue(category, out var previous) && previous != setting)
                    throw Error(ParserDiagnostics.ConflictingBitSpecifier(category));
                categories[category] = setting;
            }
            if (Take(BitSyntaxTokens.SpecifierIntroducer))
            {
                do
                {
                    string spec = Name();
                    string category;
                    switch (spec)
                    {
                        case BitSegmentTypes.Integer:
                        case BitSegmentTypes.Binary:
                        case BitSegmentTypes.Float:
                        case BitSegmentTypes.Utf8:
                        case BitSegmentTypes.Utf16:
                        case BitSegmentTypes.Utf32:
                            category = BitSpecifierCategories.Type;
                            type = spec;
                            break;
                        case BitSegmentAliases.Bytes:
                        case BitSegmentAliases.Bitstring:
                        case BitSegmentAliases.Bits:
                            category = BitSpecifierCategories.Type;
                            type = BitSegmentTypes.Binary;
                            int aliasUnit = spec == BitSegmentAliases.Bytes ? BitSyntaxDefaults.BinaryUnit : 1;
                            Merge(BitSpecifierCategories.Unit, aliasUnit.ToString(CultureInfo.InvariantCulture));
                            unit = aliasUnit;
                            break;
                        case BitByteOrders.Big:
                        case BitByteOrders.Little:
                        case BitByteOrders.Native:
                            category = BitSpecifierCategories.Endian;
                            endian = spec;
                            break;
                        case BitSignSpecifiers.Signed:
                        case BitSignSpecifiers.Unsigned:
                            category = BitSpecifierCategories.Sign;
                            signed = spec == BitSignSpecifiers.Signed;
                            break;
                        case BitUnitSpecifier.Name:
                            category = BitSpecifierCategories.Unit;
                            Expect(BitSyntaxTokens.UnitSeparator);
                            if (Current.Kind != LexerTokenKinds.Integer || !int.TryParse(Current.Text, out var parsed) || parsed is < BitUnitSpecifier.Minimum or > BitUnitSpecifier.Maximum)
                                throw Error(ParserDiagnostics.InvalidBitUnit);
                            unit = parsed;
                            position++;
                            break;
                        default:
                            throw new CompileException(CompilerDiagnosticCodes.UnsupportedSyntax, ParserDiagnostics.UnsupportedBitSpecifier(spec), Current.Start);
                    }
                    Merge(
                        category,
                        category == BitSpecifierCategories.Type ? type : category == BitSpecifierCategories.Unit ? unit!.Value.ToString(CultureInfo.InvariantCulture) : spec
                    );
                } while (Take(BitSyntaxTokens.SpecifierSeparator));
            }
            int defaultUnit = type is BitSegmentTypes.Binary or BitSegmentAliases.Bytes ? BitSyntaxDefaults.BinaryUnit : 1;
            if ((type is BitSegmentTypes.Integer or BitSegmentTypes.Float) && size is null && unit is not null)
                throw Error(ParserDiagnostics.NumericUnitRequiresSize);
            if (BitUnicode.IsUtf(type) && (size is not null || unit is not null))
                throw Error(ParserDiagnostics.UtfSizeOrUnit);
            if (size is Expr.Literal { Value: Atom { Name: BitSizeAtoms.All } } && type != BitSegmentTypes.Binary)
                throw Error(ParserDiagnostics.NonBinaryAllSize);
            if (value is Expr.Literal { Value: Cons or Nil } && BitUnicode.IsUtf(type))
            {
                foreach (var item in Cons.Items(((Expr.Literal)value).Value))
                    segments.Add(new(
                        new Expr.Literal(item),
                        null,
                        type,
                        1,
                        endian,
                        signed
                    )
                    { SourceStringLiteral = true });
            }
            else if (value is Expr.Literal { Value: Cons or Nil } && categories.Count == 0 && size is null)
            {
                foreach (var item in Cons.Items(((Expr.Literal)value).Value))
                    segments.Add(new(new Expr.Literal(item), null) { SourceStringLiteral = true });
            }
            else if (value is Expr.Literal { Value: Cons or Nil })
                segments.Add(new(
                    value,
                    size,
                    type,
                    unit ?? defaultUnit,
                    endian,
                    signed,
                    IsStringLiteral: true
                ));
            else
                segments.Add(new(
                    value,
                    size,
                    type,
                    unit ?? defaultUnit,
                    endian,
                    signed
                ));
        } while (Take(ErlangSyntaxTokens.Comma));
        Expect(ErlangSyntaxTokens.BinaryClose);

        return Finish();
    }

    private CompileException RecordError(string message) => new(CompilerDiagnosticCodes.RecordDefinition, message, Current.Start);

    private Expr RecordPredicateCall(string? module, string function, IReadOnlyList<Expr> arguments)
    {
        if (RecordPredicateSyntax.IsBuiltin(module, function) && arguments.Count == 2 && arguments[1] is Expr.Literal { Value: Atom name })
        {
            if (nativeRecords.ContainsKey(name.Name) || importedRecords.ContainsKey(name.Name))
                return new Expr.Call(
                    ErlangModuleNames.Module,
                    RecordPredicateNames.IsRecord,
                    [arguments[0], new Expr.Literal(Term.A(importedRecords.GetValueOrDefault(name.Name) ?? parsingModule ?? string.Empty)), arguments[1]]
                );
            if (!records.TryGetValue(name.Name, out var definition))
                throw RecordError(RecordDiagnostics.UndefinedRecord(name.Name));

            return new Expr.Call(ErlangModuleNames.Module, function, [arguments[0], arguments[1], new Expr.Literal(Term.I(definition.Fields.Count + 1))]);
        }

        return new Expr.Call(module, function, arguments);
    }

    private Expr RecordInfo(IReadOnlyList<Expr> arguments)
    {
        if (arguments.Count == 2 && arguments[1] is Expr.Literal { Value: Atom native } && nativeRecords.ContainsKey(native.Name))
            throw RecordError(NativeRecordDiagnostics.RecordInfo);
        if (arguments.Count != 2 || arguments[0] is not Expr.Literal { Value: Atom info } || arguments[1] is not Expr.Literal { Value: Atom name } || !records.TryGetValue(name.Name, out var definition))
            throw RecordError(RecordDiagnostics.InvalidInfo);

        return info.Name switch
        {
            RecordAtoms.Fields => new Expr.Literal(Cons.From(definition.Fields.Select(field => Term.A(field.Name)))),
            RecordAtoms.Size => new Expr.Literal(Term.I(definition.Fields.Count + 1)),
            _ => throw RecordError(RecordDiagnostics.InvalidInfo)
        };
    }

    private Expr ParseRecord(Expr? recordBase)
    {
        if (Current.Kind is LexerTokenKinds.Variable or LexerTokenKinds.Keyword ||
            nativeRecords.ContainsKey(Current.Text) || importedRecords.ContainsKey(Current.Text) ||
            position + 1 < tokens.Count && tokens[position + 1].Text == ErlangSyntaxTokens.ModuleQualifier)
            return ParseNativeRecord(recordBase);
        Token constructionToken = tokens[position - 1];
        Token recordToken = Current;
        string name = Name();
        if (!records.TryGetValue(name, out var definition))
            throw RecordError(RecordDiagnostics.UndefinedRecord(name));

        int FieldIndex(string field)
        {
            for (int index = 0; index < definition.Fields.Count; index++)
                if (definition.Fields[index].Name == field)
                    return index + 1;

            throw RecordError(RecordDiagnostics.UndefinedField(name, field));
        }
        if (Take(ErlangSyntaxTokens.RecordSelectionSeparator))
        {
            int index = FieldIndex(Name());
            int recordLine = Array.BinarySearch(sourceLineStarts, recordToken.Start);

            return recordBase is null ? new Expr.Literal(Term.I(index + 1)) : new Expr.RecordAccess(
                recordBase,
                name,
                definition.Fields.Count + 1,
                index
            )
            {
                SourceLine = recordToken.PreprocessorLine != 0
                    ? recordToken.PreprocessorLine
                    : recordLine >= 0 ? recordLine + 1 : ~recordLine,
                PreprocessorFile = recordToken.PreprocessorFile
            };
        }
        Expect(ErlangSyntaxTokens.OpenTuple);
        var fields = new List<RecordField>();
        Expr? wildcard = null;
        Token? firstUpdateField = null;
        int firstUpdateIndex = int.MaxValue;
        if (!Take(ErlangSyntaxTokens.CloseTuple))
        {
            do
            {
                string field;
                if (Current.Kind == LexerTokenKinds.Variable && Current.Text == VariableScopeNames.Wildcard)
                {
                    field = VariableScopeNames.Wildcard;
                    position++;
                }
                else
                {
                    Token fieldToken = Current;
                    field = Name();
                    int index = FieldIndex(field);
                    if (recordBase is not null && index < firstUpdateIndex)
                    {
                        // Tuple-record expansion sorts setelement updates by field index.
                        firstUpdateField = fieldToken;
                        firstUpdateIndex = index;
                    }
                }
                if (fields.Any(value => value.Name == field))
                    throw RecordError(RecordDiagnostics.DuplicateField(field));
                Expect(ErlangOperators.Match);
                Expr value = Expression();
                fields.Add(new(field, value));
                if (field == VariableScopeNames.Wildcard)
                    wildcard = value;
            } while (Take(ErlangSyntaxTokens.Comma));
            Expect(ErlangSyntaxTokens.CloseTuple);
        }
        if (recordBase is null)
        {
            int constructionLine = Array.BinarySearch(sourceLineStarts, constructionToken.Start);

            return new Expr.RecordConstruction(definition, fields, wildcard)
            {
                SourceLine = constructionToken.PreprocessorLine != 0
                    ? constructionToken.PreprocessorLine
                    : constructionLine >= 0 ? constructionLine + 1 : ~constructionLine,
                PreprocessorFile = constructionToken.PreprocessorFile
            };
        }
        if (wildcard is not null)
            throw RecordError(RecordDiagnostics.WildcardUpdate);

        int updateLine = 0;
        if (firstUpdateField is { } token)
        {
            int fieldLine = Array.BinarySearch(sourceLineStarts, token.Start);
            updateLine = token.PreprocessorLine != 0
                ? token.PreprocessorLine
                : fieldLine >= 0 ? fieldLine + 1 : ~fieldLine;
        }

        return new Expr.RecordUpdate(
            recordBase,
            name,
            definition.Fields.Count + 1,
            fields.Select(field => new RecordUpdateField(FieldIndex(field.Name), field.Value)).ToArray()
        )
        {
            FailureSourceLine = updateLine,
            FailureSourceFile = firstUpdateField?.PreprocessorFile
        };
    }

    private Expr ParseMap(Expr? mapBase, Token? source = null)
    {
        Expect(ErlangSyntaxTokens.OpenTuple);
        var fields = new List<MapField>();
        if (!Take(ErlangSyntaxTokens.CloseTuple))
        {
            do
            {
                var key = Expression();
                bool exact;
                if (Take(ErlangSyntaxTokens.MapExactField))
                    exact = true;
                else if (Take(ErlangSyntaxTokens.MapAssociation))
                    exact = false;
                else
                    throw Error(ParserDiagnostics.ExpectedMapFieldOperator);
                fields.Add(new(key, Expression(), exact));
                if (mapBase is null && source is not null && Take(ErlangSyntaxTokens.ComprehensionSeparator))
                {
                    int lineIndex = Array.BinarySearch(sourceLineStarts, source.Start);

                    return new Expr.MapComprehension(fields, ComprehensionQualifiers(ErlangSyntaxTokens.CloseTuple))
                    {
                        SourceLine = source.PreprocessorLine != 0 ? source.PreprocessorLine : lineIndex >= 0 ? lineIndex + 1 : ~lineIndex,
                        PreprocessorFile = source.PreprocessorFile
                    };
                }
            } while (Take(ErlangSyntaxTokens.Comma));
            Expect(ErlangSyntaxTokens.CloseTuple);
        }

        if (mapBase is null || source is null)
        {
            return new Expr.Map(mapBase, fields);
        }

        // erl_parse.yrl annotates updates with the '#' token, even for a
        // multiline base or a field list on a later line.
        int updateIndex = Array.BinarySearch(sourceLineStarts, source.Start);

        return new Expr.Map(mapBase, fields)
        {
            FailureSourceLine = source.PreprocessorLine != 0
                ? source.PreprocessorLine
                : updateIndex >= 0 ? updateIndex + 1 : ~updateIndex,
            FailureSourceFile = source.PreprocessorFile
        };
    }

    private List<Expr> Arguments()
    {
        var args = new List<Expr>();
        if (!Take(ErlangSyntaxTokens.CloseParenthesis))
        {
            do
            {
                args.Add(Expression());
            } while (Take(ErlangSyntaxTokens.Comma));
            Expect(ErlangSyntaxTokens.CloseParenthesis);
        }

        return args;
    }

    public static Pattern ToPattern(Expr e) => e switch
    {
        NativeRecordExpression { Operation: NativeRecordOperation.Construct } record => new NativeRecordPattern(
            record.Module,
            record.Name,
            record.Caller,
            record.External,
            record.Fields.Select(field => new NativeRecordPatternField(field.Name, ToPattern(field.Value))).ToArray()
        ),
        Expr.RecordConstruction record => RecordExpressions.Pattern(record),
        Expr.Match match => new AliasPattern(match.Pattern, ToPattern(match.Value)),
        Expr.Binary { Operator: ErlangOperators.Append } prefix => PrefixPattern(prefix),
        Expr.Bits bits => BitPattern.FromExpression(bits),
        Expr.Map { Base: null } m when m.Fields.All(f => f.Exact) => new MapPattern(m.Fields.Select(f => new MapPatternField(f.Key, ToPattern(f.Value))).ToArray()),
        Expr.Literal l => new Pattern.Literal(l.Value),
        Expr.Variable v => new Pattern.Variable(v.Name),
        Expr.Tuple t => new Pattern.Tuple(t.Items.Select(ToPattern).ToArray()),
        Expr.List l => new Pattern.List(l.Items.Select(ToPattern).ToArray(), l.Tail is null ? null : ToPattern(l.Tail)),
        Expr.Unary or Expr.Binary when PatternArithmetic.TryFold(e) is { } folded => folded,
        _ => throw new CompileException(CompilerDiagnosticCodes.InvalidPattern, ParserDiagnostics.InvalidPattern, 0)
    };

    private static Pattern PrefixPattern(Expr.Binary prefix)
    {
        var items = new List<Pattern>();
        if (!PrefixItems(prefix.Left, items))
            throw new CompileException(CompilerDiagnosticCodes.InvalidPattern, ParserDiagnostics.InvalidPattern, 0);
        var suffix = ToPattern(prefix.Right);

        if (items.Count == 0)
        {
            return suffix;
        }

        var list = new Pattern.List(items, suffix);
        prefixPatterns.Add(list, prefix);

        return list;
    }

    private static bool PrefixItems(Expr expression, List<Pattern> items)
    {
        if (expression is Expr.Literal literal)
        {
            Term value = literal.Value;
            while (value is Cons { Head: Integer } cell)
            {
                items.Add(new Pattern.Literal(cell.Head));
                value = cell.Tail;
            }

            return value is Nil;
        }
        if (expression is not Expr.List list)
            return false;
        foreach (var item in list.Items)
        {
            if (item is not Expr.Literal { Value: Integer } integer)
                return false;
            items.Add(new Pattern.Literal(integer.Value));
        }

        return list.Tail is null || PrefixItems(list.Tail, items);
    }

    private readonly Dictionary<string, NativeRecordDefinition> nativeRecords = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> importedRecords = new(StringComparer.Ordinal);
    private readonly HashSet<string> exportedRecords = new(StringComparer.Ordinal);
    private string? parsingModule;

    private string NativeName()
    {
        if (Current.Kind is not (LexerTokenKinds.Atom or LexerTokenKinds.QuotedAtom or LexerTokenKinds.Variable or LexerTokenKinds.Keyword))
            throw Error(ParserDiagnostics.ExpectedAtom);

        return tokens[position++].Text;
    }

    private void NativeDeclaration()
    {
        bool parenthesized = Take(ErlangSyntaxTokens.OpenParenthesis);
        Expect(ErlangSyntaxTokens.MapPrefix);
        if (Current.Kind == LexerTokenKinds.Variable && Current.Text == NativeRecordGrammarNames.AnonymousRecord)
            throw Error(ParserDiagnostics.ExpectedAtom);
        string name = NativeName();
        if (nativeRecords.ContainsKey(name) || records.ContainsKey(name))
            throw RecordError(RecordDiagnostics.DuplicateRecord(name));
        if (importedRecords.TryGetValue(name, out var importedModule))
            throw RecordError(NativeRecordDiagnostics.RedefineImported(importedModule, name));
        Expect(ErlangSyntaxTokens.OpenTuple);
        var fields = new List<KeyValuePair<Atom, Term?>>();
        var fieldTypes = new List<NativeRecordFieldType>();
        if (!Take(ErlangSyntaxTokens.CloseTuple))
        {
            do
            {
                int fieldOffset = Current.Start;
                string field = Name();
                if (fields.Any(value => value.Key.Name == field))
                    throw RecordError(RecordDiagnostics.DuplicateField(field));
                Term? value = null;
                if (Take(ErlangOperators.Match))
                {
                    try
                    {
                        value = NativeRecordDefault.Read(Expression(), Current.Start);
                    }
                    catch (Exception exception) when (exception is CompileException or ErlangException)
                    {
                        throw new CompileException(CompilerDiagnosticCodes.RecordDefinition, NativeRecordDiagnostics.InvalidDefault(name, field), fieldOffset);
                    }
                }
                if (Take(NativeRecordTypeTokens.Annotation))
                {
                    var parser = new NativeRecordTypeParser(tokens, source, position);
                    Term type = parser.Parse();
                    position = parser.Position;
                    fieldTypes.Add(new(Term.A(field), type, fieldOffset));
                }
                fields.Add(new(Term.A(field), value));
            } while (Take(ErlangSyntaxTokens.Comma));
            Expect(ErlangSyntaxTokens.CloseTuple);
        }
        if (parenthesized)
            Expect(ErlangSyntaxTokens.CloseParenthesis);
        ExpectFormTerminator();
        nativeRecords.Add(name, new(
            name,
            false,
            fields,
            fieldTypes
        ));
    }

    private void NativeRecordAttribute(string attribute)
    {
        string? module = null;
        if (attribute == NativeRecordAttributeNames.Import)
        {
            module = Name();
            Expect(ErlangSyntaxTokens.Comma);
        }
        Expect(ErlangSyntaxTokens.OpenList);
        if (!Take(ErlangSyntaxTokens.CloseList))
        {
            do
            {
                string name = Name();
                if (module is null)
                {
                    if (!exportedRecords.Add(name))
                        throw RecordError(NativeRecordDiagnostics.DuplicateExport(name));
                }
                else
                {
                    if (importedRecords.ContainsKey(name))
                        throw RecordError(NativeRecordDiagnostics.RedefineImported(module, name));
                    if (nativeRecords.ContainsKey(name) || records.ContainsKey(name))
                        throw RecordError(NativeRecordDiagnostics.RedefineLocal(name));
                    importedRecords.Add(name, module);
                }
            } while (Take(ErlangSyntaxTokens.Comma));
            Expect(ErlangSyntaxTokens.CloseList);
        }
        Expect(ErlangSyntaxTokens.CloseParenthesis);
        ExpectFormTerminator();
    }

    private Expr ParseNativeRecord(Expr? recordBase)
    {
        int sourceOffset = tokens[position - 1].Start;
        string firstKind = Current.Kind;
        bool anonymous = firstKind == LexerTokenKinds.Variable && Current.Text == NativeRecordGrammarNames.AnonymousRecord;
        string first = NativeName();
        bool external = Take(ErlangSyntaxTokens.ModuleQualifier);
        if (external && firstKind is not (LexerTokenKinds.Atom or LexerTokenKinds.QuotedAtom))
            throw Error(ParserDiagnostics.ExpectedAtom);
        string module = external ? first : importedRecords.GetValueOrDefault(first) ?? parsingModule ?? string.Empty;
        string? name = external ? NativeName() : anonymous ? null : first;
        external |= name is not null && importedRecords.ContainsKey(name);
        if (!external && name is not null && !nativeRecords.ContainsKey(name))
            throw RecordError(NativeRecordDiagnostics.Undefined(name));
        if (Take(ErlangSyntaxTokens.RecordSelectionSeparator))
        {
            string field = Name();
            if (recordBase is null)
                throw RecordError(NativeRecordDiagnostics.Index(name ?? NativeRecordGrammarNames.AnonymousRecord, field));

            return new NativeRecordExpression(
                NativeRecordOperation.Access,
                module,
                name,
                parsingModule ?? string.Empty,
                external,
                recordBase,
                [new(field, new Expr.Literal(Nil.Value))]
            );
        }
        Expect(ErlangSyntaxTokens.OpenTuple);
        var fields = new List<RecordField>();
        var fieldOffsets = new Dictionary<string, int>(StringComparer.Ordinal);
        if (!Take(ErlangSyntaxTokens.CloseTuple))
        {
            do
            {
                if (Current.Kind == LexerTokenKinds.Variable && Current.Text == NativeRecordGrammarNames.MultiFieldInitializer)
                    throw RecordError(NativeRecordDiagnostics.MultiField);
                int fieldOffset = Current.Start;
                string field = Name();
                if (fields.Any(value => value.Name == field))
                    throw RecordError(RecordDiagnostics.DuplicateField(field));
                Expect(ErlangOperators.Match);
                fieldOffsets.Add(field, fieldOffset);
                fields.Add(new(field, Expression()));
            } while (Take(ErlangSyntaxTokens.Comma));
            Expect(ErlangSyntaxTokens.CloseTuple);
        }

        return new NativeRecordExpression(
            recordBase is null ? NativeRecordOperation.Construct : NativeRecordOperation.Update,
            module,
            name,
            parsingModule ?? string.Empty,
            external,
            recordBase,
            fields
        )
        {
            FieldOffsets = new System.Collections.ObjectModel.ReadOnlyDictionary<string, int>(fieldOffsets),
            SourceOffset = sourceOffset,
            Declaration = !external && name is not null ? nativeRecords[name] : null
        };
    }

}
