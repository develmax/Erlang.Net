using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Erlang.Compiler;

public static partial class CodeGeneration
{
    private const string E = "global::Erlang.Compiler.Expr.";
    private const string P = "global::Erlang.Pattern.";

    private static string Quote(string text) => JsonSerializer.Serialize(text);

    private static string Array<T>(IEnumerable<T> items, Func<T, string> emit, string type) => "new " + type + "[]{" + string.Join(',', items.Select(emit)) + "}";

    public static string TermCode(Term term) => term switch
    {
        Atom a => "global::Erlang.Term.A(" + Quote(a.Name) + ")",
        Integer i => "new global::Erlang.Integer(global::System.Numerics.BigInteger.Parse(" + Quote(i.ToString()) + ",global::System.Globalization.CultureInfo.InvariantCulture))",
        FloatTerm f => "new global::Erlang.FloatTerm(" + f.Value.ToString("R", CultureInfo.InvariantCulture) + "d)",
        Nil => "global::Erlang.Nil.Value",
        Cons c => ListLiteral(c),
        TupleTerm t => "new global::Erlang.TupleTerm(" + Array(t.Items, TermCode, "global::Erlang.Term") + ")",
        MapTerm m => "new global::Erlang.MapTerm(" + Array(
            m.Entries,
            f => "new global::System.Collections.Generic.KeyValuePair<global::Erlang.Term,global::Erlang.Term>(" + TermCode(f.Key) + "," + TermCode(f.Value) + ")",
            "global::System.Collections.Generic.KeyValuePair<global::Erlang.Term,global::Erlang.Term>"
        ) + ")",
        BitString bits => "new global::Erlang.BitString(new byte[]{" + string.Join(',', bits.ToArray()) + "}," + bits.BitLength + ")",
        _ => throw new NotSupportedException(CodeGenerationDiagnostics.UnsupportedLiteral(term.GetType().Name))
    };

    private static string ListLiteral(Cons c)
    {
        var items = new List<Term>();
        Term tail = c;
        while (tail is Cons cell)
        {
            items.Add(cell.Head);
            tail = cell.Tail;
        }

        return "global::Erlang.Cons.From(" + Array(items, TermCode, "global::Erlang.Term") + "," + TermCode(tail) + ")";
    }

    private static string PatternCode(Pattern p) => p switch
    {
        NativeRecordPattern record => NativePatternCode(record),
        AliasPattern alias => "new global::Erlang.AliasPattern(" + PatternCode(alias.Left) + "," + PatternCode(alias.Right) + ")",
        Pattern.Any => "new " + P + "Any()",
        Pattern.Variable v => "new " + P + "Variable(" + Quote(v.Name) + ")",
        Pattern.Literal l => "new " + P + "Literal(" + TermCode(l.Value) + ")",
        Pattern.Tuple t => "new " + P + "Tuple(" + Array(t.Items, PatternCode, "global::Erlang.Pattern") + ")",
        Pattern.List l => "new " + P + "List(" + Array(l.Items, PatternCode, "global::Erlang.Pattern") + "," + (l.Tail is null ? "null" : PatternCode(l.Tail)) + ")",
        MapPattern m => "new global::Erlang.Compiler.MapPattern(" + Array(
            m.Fields,
            f => "new global::Erlang.Compiler.MapPatternField(" + ExpressionCode(f.Key) + "," + PatternCode(f.Value) + ")",
            "global::Erlang.Compiler.MapPatternField"
        ) + ")",
        BitPattern bits => "new global::Erlang.Compiler.BitPattern(" + Array(
            bits.Segments,
            s => "new global::Erlang.Compiler.BitPatternSegment(" + PatternCode(s.Value) + "," + BitSegmentCode(s.Specification) + ")",
            "global::Erlang.Compiler.BitPatternSegment"
        ) + ")",
        _ => throw new NotSupportedException()
    };

    private static string ClauseCode(Clause c) => "new global::Erlang.Compiler.Clause(" + Array(c.Patterns, PatternCode, "global::Erlang.Pattern") + "," + Optional(c.Guard) + "," + ExpressionCode(c.Body) + ")";

    private static string Clauses(IReadOnlyList<Clause> clauses) => Array(clauses, ClauseCode, "global::Erlang.Compiler.Clause");

    private static string Expressions(IReadOnlyList<Expr> expressions) => Array(expressions, ExpressionCode, "global::Erlang.Compiler.Expr");

    private static string Optional(Expr? expression) => expression is null ? "null" : ExpressionCode(expression);

    private static string BitSegmentCode(BitSegment s) => "new global::Erlang.Compiler.BitSegment(" + ExpressionCode(s.Value) + "," + Optional(s.Size) + "," + Quote(s.Type) + "," + s.Unit + "," + Quote(s.Endian) + "," + (s.Signed ? "true" : "false") + "," + (s.IsStringLiteral ? "true" : "false") + ")";

    public static string ExpressionCode(Expr expression) => expression switch
    {
        NativeRecordExpression record => NativeExpressionCode(record),
        Expr.RecordConstruction record => ExpressionCode(RecordExpressions.Create(record)),
        Expr.RecordAccess record => "new " + E + "RecordAccess(" + ExpressionCode(record.Value) + "," + Quote(record.Name) + "," + record.Arity + "," + record.Index + ")",
        Expr.RecordUpdate record => "new " + E + "RecordUpdate(" + ExpressionCode(record.Value) + "," + Quote(record.Name) + "," + record.Arity + "," + Array(
            record.Fields,
            field => "new global::Erlang.Compiler.RecordUpdateField(" + field.Index + "," + ExpressionCode(field.Value) + ")",
            "global::Erlang.Compiler.RecordUpdateField"
        ) + ")",
        Expr.Literal l => "new " + E + "Literal(" + TermCode(l.Value) + ")",
        Expr.Variable v => "new " + E + "Variable(" + Quote(v.Name) + ")",
        Expr.Tuple t => "new " + E + "Tuple(" + Expressions(t.Items) + ")",
        Expr.List l => "new " + E + "List(" + Expressions(l.Items) + "," + Optional(l.Tail) + ")",
        Expr.ListComprehension c => "new " + E + "ListComprehension(" + Expressions(c.Items) + "," + Array(c.Qualifiers, ComprehensionQualifierCode, "global::Erlang.Compiler.ComprehensionQualifier") + ")" + ComprehensionSourceCode.Initializer(c.Source),
        Expr.BinaryComprehension c => "new " + E + "BinaryComprehension(" + ExpressionCode(c.Body) + "," + Array(c.Qualifiers, ComprehensionQualifierCode, "global::Erlang.Compiler.ComprehensionQualifier") + ")",
        Expr.MapComprehension m => "new " + E + "MapComprehension(" + Array(
            m.Fields,
            f => "new global::Erlang.Compiler.MapField(" + ExpressionCode(f.Key) + "," + ExpressionCode(f.Value) + ",false)",
            "global::Erlang.Compiler.MapField"
        ) + "," + Array(m.Qualifiers, ComprehensionQualifierCode, "global::Erlang.Compiler.ComprehensionQualifier") + ")",
        Expr.Map m => "new " + E + "Map(" + Optional(m.Base) + "," + Array(
            m.Fields,
            f => "new global::Erlang.Compiler.MapField(" + ExpressionCode(f.Key) + "," + ExpressionCode(f.Value) + "," + (f.Exact ? "true" : "false") + ")",
            "global::Erlang.Compiler.MapField"
        ) + ")",
        Expr.Bits bits => "new " + E + "Bits(" + Array(bits.Segments, BitSegmentCode, "global::Erlang.Compiler.BitSegment") + "){SourceLine=" + bits.SourceLine + "}",
        Expr.Unary u => SourceOperatorCode.Unary(u, Quote(u.Operator), ExpressionCode(u.Operand)),
        Expr.Binary b => SourceOperatorCode.Binary(
            b,
            Quote(b.Operator),
            ExpressionCode(b.Left),
            ExpressionCode(b.Right)
        ),
        Expr.Call c when RecordPredicateSyntax.HasLiteralNonpositiveSize(c) => "new " + E + "Literal(" + TermCode(Term.A(ErlangBooleanAtoms.False)) + ")",
        Expr.Call c => SourceFunctionCode.Call(
            c,
            c.Module is null ? "null" : Quote(c.Module),
            Quote(c.Function),
            Expressions(c.Arguments)
        ),
        Expr.Apply a => SourceFunctionCode.Apply(a, ExpressionCode(a.Function), Expressions(a.Arguments)),
        Expr.Match m => "new " + E + "Match(" + PatternCode(m.Pattern) + "," + ExpressionCode(m.Value) + ")",
        Expr.MaybeMatch m => "new " + E + "MaybeMatch(" + PatternCode(m.Pattern) + "," + ExpressionCode(m.Value) + ")",
        Expr.Maybe conditional => "new " + E + "Maybe(" + Expressions(conditional.Items) + "," + Clauses(conditional.Clauses) + ")",
        Expr.Sequence s => "new " + E + "Sequence(" + Expressions(s.Items) + ")",
        Expr.Block block => "new " + E + "Block(" + ExpressionCode(block.Body) + ")",
        Expr.Catch caught => "new " + E + "Catch(" + ExpressionCode(caught.Operand) + ")",
        Expr.Try tried => "new " + E + "Try(" + ExpressionCode(tried.Body) + "," + Clauses(tried.Clauses) + "," + Clauses(tried.Catches) + "," + Optional(tried.After) + ")",
        Expr.GuardAlternatives s => "new " + E + "GuardAlternatives(" + Expressions(s.Items) + ")",
        Expr.Case c => "new " + E + "Case(" + ExpressionCode(c.Value) + "," + Clauses(c.Clauses) + ")",
        Expr.If i => "new " + E + "If(" + Clauses(i.Clauses) + ")",
        Expr.Receive r => "new " + E + "Receive(" + Clauses(r.Clauses) + "," + Optional(r.Timeout) + "," + Optional(r.After) + ")",
        Expr.Fun f => SourceFunctionCode.Anonymous(f, Clauses(f.Clauses)),
        Expr.FunctionReference f => "new " + E + "FunctionReference(" + Quote(f.Name) + "," + f.Arity.ToString(CultureInfo.InvariantCulture) + ")",
        _ => throw new NotSupportedException()
    };

    private static string ComprehensionQualifierCode(ComprehensionQualifier qualifier)
        => ComprehensionQualifierExpression(qualifier) + "{SourceLine=" + qualifier.SourceLine + "}";

    private static string ComprehensionQualifierExpression(ComprehensionQualifier qualifier) => qualifier switch
    {
        ComprehensionQualifier.Generator g => "new global::Erlang.Compiler.ComprehensionQualifier.Generator(" + PatternCode(g.Pattern) + "," + ExpressionCode(g.Source) + "," + (g.Strict ? "true" : "false") + ")",
        ComprehensionQualifier.BinaryGenerator g => "new global::Erlang.Compiler.ComprehensionQualifier.BinaryGenerator((global::Erlang.Compiler.BitPattern)" + PatternCode(g.Pattern) + "," + ExpressionCode(g.Source) + "," + (g.Strict ? "true" : "false") + ")",
        ComprehensionQualifier.MapGenerator g => "new global::Erlang.Compiler.ComprehensionQualifier.MapGenerator(" + PatternCode(g.Pattern) + "," + ExpressionCode(g.Source) + "," + (g.Strict ? "true" : "false") + ")",
        ComprehensionQualifier.Zip zip => "new global::Erlang.Compiler.ComprehensionQualifier.Zip(" + Array(zip.Generators, ComprehensionQualifierCode, "global::Erlang.Compiler.ComprehensionQualifier") + ")",
        ComprehensionQualifier.Filter f => "new global::Erlang.Compiler.ComprehensionQualifier.Filter(" + ExpressionCode(f.Expression) + ")",
        _ => throw new NotSupportedException()
    };

    public static string CompileModule(string source, string sourcePath)
    {
        var module = new Parser(source).ParseModule();

        return ModuleCode(module with { SourceFilePath = sourcePath }, sourcePath);
    }

    public static byte[] CompileBeamModule(string source, string sourcePath) =>
        CompileBeamModule(sourcePath, new BeamMacroPreprocessor(source, sourcePath));

    public static byte[] CompileBeamFile(
        string sourcePath,
        string? otpLibraryDirectory = null,
        IReadOnlyList<string>? includeDirectories = null,
        BeamReleaseBuildProfile? buildProfile = null
    )
    {
        sourcePath = Path.GetFullPath(sourcePath);

        return CompileBeamModule(
            sourcePath,
            OpenBeamSource(
                sourcePath,
                otpLibraryDirectory,
                includeDirectories,
                buildProfile
            ),
            buildProfile
        );
    }

    private static BeamMacroPreprocessor OpenBeamSource(
        string sourcePath,
        string? otpLibraryDirectory,
        IReadOnlyList<string>? includeDirectories,
        BeamReleaseBuildProfile? buildProfile
    )
    {
        string source = File.ReadAllText(sourcePath);
        var resolver = new BeamIncludeResolver(
            otpLibraryDirectory is null ? null : Path.GetFullPath(otpLibraryDirectory),
            includeDirectories?.Select(Path.GetFullPath).ToArray() ?? [],
            buildProfile?.RecordedIncludeSearchDirectories,
            buildProfile?.IncludePathMap,
            sourcePath,
            buildProfile?.RecordedExecutableIncludePaths
        );

        bool deterministic = buildProfile is null || buildProfile.RecordedCompileOptions?.Contains(Term.A("deterministic")) == true;

        return new(
            source,
            sourcePath,
            resolver,
            deterministic,
            buildProfile?.PreprocessorDefinitions
        );
    }

    private static byte[] CompileBeamModule(string sourcePath, BeamMacroPreprocessor preprocessor, BeamReleaseBuildProfile? buildProfile = null)
    {
        var tokens = preprocessor.Run();
        string source = preprocessor.CombinedSource;
        var parser = new Parser(source, tokens, allowBeamOnLoad: true);
        var module = parser.ParseModule();

        return EmitParsedBeam(
            sourcePath,
            preprocessor,
            buildProfile,
            tokens,
            source,
            parser,
            module
        );
    }

    private static byte[] EmitParsedBeam(
        string sourcePath,
        BeamMacroPreprocessor preprocessor,
        BeamReleaseBuildProfile? buildProfile,
        IReadOnlyList<Token> tokens,
        string source,
        Parser parser,
        ModuleDefinition module,
        BeamModuleMetadata? importedMetadata = null
    )
    {
        if (!string.Equals(Path.GetFileNameWithoutExtension(sourcePath), module.Name, StringComparison.Ordinal))
        {
            throw new NotSupportedException(BeamEmissionFormat.ModuleFileMismatch);
        }

        var functions = module.DeclaredFunctions;
        var exports = module.DeclaredExports.ToHashSet();
        if (functions.Any(function => function.Name == "module_info"))
        {
            throw new NotSupportedException(BeamEmissionFormat.Unsupported);
        }

        // v3_core:module/2 runs before closure lifting. Without a -nifs
        // declaration a static load_nif/2 call marks every top-level Core
        // definition, including the predefined module functions. An explicit
        // empty declaration suppresses this fallback.
        if (module.DeclaredNifs is null && functions.Any(function =>
            LocalFunctionEntries.ClauseExpressions(function.Clauses).SelectMany(LocalFunctionEntries.Walk)
                .Any(node => node is Expr.Call
                {
                    DynamicRemote: false, Module: ErlangModuleNames.Module, Function: SourceLoadNifNames.Function, Arguments.Count: 2
                })))
        {
            module = module with { DeclaredNifs = module.Functions.Select(item => (item.Name, item.Arity)).ToArray() };
        }

        var lines = BeamSourceForms.FunctionLines(tokens, module);
        var profileInlining = BeamReleaseLeafInliningPlan.Read(module, buildProfile);
        bool automaticInlining = module.AutomaticInlining && !profileInlining.SuppressAutomatic
            || profileInlining.Size is not null;
        if (module.InlineTargets.Count != 0 || automaticInlining)
        {
            (functions, lines) = BeamTargetedInlining.Apply(
                module,
                lines,
                exports,
                profileInlining
            );
        }
        bool debugInstructions = UsesBeamDebugInstructions(buildProfile);
        if (!debugInstructions)
        {
            functions = BeamComparisonControlFlow.Rewrite(functions);
        }

        bool coreMapCallsEnabled = !debugInstructions
            && !HasReleaseCompileOption(buildProfile, CompilerOptionNames.DisableCoreOptimization)
            && !HasReleaseCompileOption(buildProfile, CompilerOptionNames.DisableCoreFolding);
        if (coreMapCallsEnabled)
        {
            functions = BeamMapCoreCalls.Rewrite(functions, module.CallBindings);
        }

        if (!module.DisableModuleOptimization && !module.HasOtherCompileOptions)
        {
            functions = BeamImmediateEffectClosures.Inline(functions);
        }
        // As in sys_core_fold and beam_clean, start at public entries and
        // keep edges through both direct calls and local fun references.
        // A dynamic remote dispatch cannot reach a private local definition.
        // Keep the conservative opaque-dispatch check for transformed code.
        if (module.HasResolvedDiameterRecordTransform || coreMapCallsEnabled && !module.DisableModuleOptimization)
        {
            (functions, lines) = BeamSourceReachability.Retain(
                functions,
                lines,
                IsEmissionRoot,
                module.HasResolvedDiameterRecordTransform ? module.Name : null
            );
        }

        bool IsEmissionRoot(FunctionDefinition function)
        {
            var signature = (function.Name, function.Arity);

            return exports.Contains(signature) || function.Arity == 0 && function.Name == module.OnLoadFunction
                || module.DeclaredNifs?.Contains(signature) == true;
        }

        BeamModuleMetadata metadata = importedMetadata ?? BuildBeamMetadata(
            module,
            tokens,
            source,
            exports,
            preprocessor,
            parser,
            buildProfile
        );

        string? lineFile = buildProfile?.RecordedSourceFile
            ?? (buildProfile is { RecordSourceFileInLineTable: true } ? buildProfile.SourcePath : null);

        bool inlineListFunctions = buildProfile?.RecordedCompileOptions?.Contains(Term.A(CompilerOptionNames.InlineListFunctions))
            ?? buildProfile?.WarningOptions.Contains(CompilerOptionNames.InlineListFunctions) ?? false;

        return new BeamModuleCompiler(
            module.Name,
            lineFile,
            module,
            preprocessor.MaybeEnabled,
            automaticCoreInlining: automaticInlining && !module.HasOtherCompileOptions && module.InlineTargets.Count == 0
                && !inlineListFunctions,
            entryTupleAliasesEnabled: !DisableEntryTupleAliases(buildProfile),
            inlineListFunctions: inlineListFunctions
        )
        {
            ErasesCoreClosureIds = automaticInlining,
            CoreMapCallsEnabled = coreMapCallsEnabled
        }.Emit(
            functions,
            lines,
            exports,
            metadata
        );
    }

    internal static (BeamModuleMetadata Metadata, bool MaybeEnabled) PrepareReleasePassSource(
        string sourcePath,
        string? otpLibraryDirectory,
        IReadOnlyList<string>? includeDirectories,
        BeamReleaseBuildProfile profile,
        Func<string, bool> admitParseTransform
    )
    {
        string path = Path.GetFullPath(sourcePath);
        var preprocessor = OpenBeamSource(
            path,
            otpLibraryDirectory,
            includeDirectories,
            profile
        );
        var tokens = preprocessor.Run();
        string source = preprocessor.CombinedSource;
        var parser = new Parser(source, tokens, allowBeamOnLoad: true)
        {
            AdmitParseTransform = admitParseTransform
        };
        var module = parser.ParseModule();
        if (!string.Equals(Path.GetFileNameWithoutExtension(path), module.Name, StringComparison.Ordinal))
        {
            throw new NotSupportedException(BeamEmissionFormat.ModuleFileMismatch);
        }

        if (module.DeclaredFunctions.Any(function => function.Name == "module_info"))
        {
            throw new NotSupportedException(BeamEmissionFormat.Unsupported);
        }

        var metadata = BuildBeamMetadata(
            module,
            tokens,
            source,
            module.DeclaredExports.ToHashSet(),
            preprocessor,
            parser,
            profile,
            prepareForms: true
        );

        return (metadata, preprocessor.MaybeEnabled);
    }

    private static BeamModuleMetadata BuildBeamMetadata(
        ModuleDefinition module,
        IReadOnlyList<Token> tokens,
        string source,
        IReadOnlySet<(string Name, int Arity)> exports,
        BeamMacroPreprocessor preprocessor,
        Parser parser,
        BeamReleaseBuildProfile? buildProfile,
        bool prepareForms = false,
        Dictionary<Term, Expr>? expressionForms = null
    )
    {
        var specs = buildProfile is null && module.Documentation.Count == 0 && !module.HasGeneratedEunitTest
            ? new Dictionary<int, Parser.ReleaseSpec>()
            : BeamSourceForms.Starts(tokens)
                .Where(index => tokens[index].Text == ErlangSyntaxTokens.AttributeIntroducer && tokens[index + 1].Text == "spec")
                .ToDictionary(index => index, index => Parser.ReadReleaseSpec(source, tokens, index + 2));
        string? documentationSource = buildProfile?.SourcePath;
        if (buildProfile is { RecordedSourceFile: { } recordedFile })
        {
            int directoryEnd = Math.Max(buildProfile.SourcePath.LastIndexOf('/'), buildProfile.SourcePath.LastIndexOf('\\')) + 1;
            documentationSource = buildProfile.SourcePath[..directoryEnd] + recordedFile;
        }
        byte[]? docs = buildProfile is { EmitDocumentation: false } ? null : BeamDocumentationWriter.Build(
            module,
            tokens,
            source,
            exports,
            specs.Values,
            documentationSource,
            buildProfile?.RecordedIncludeFiles
        );

        return buildProfile is null
            ? new BeamModuleMetadata(module.Attributes, docs)
            : BeamReleaseMetadataWriter.Build(
                module,
                tokens,
                source,
                buildProfile,
                docs,
                specs,
                preprocessor.FileTransitions,
                parser,
                prepareForms,
                expressionForms
            );
    }

    private static bool DisableEntryTupleAliases(BeamReleaseBuildProfile? profile)
    {
        return HasReleaseCompileOption(profile, CompilerOptionNames.DisableCoreAliases)
            || HasReleaseCompileOption(profile, CompilerOptionNames.DisableCoreOptimization)
            || UsesBeamDebugInstructions(profile);
    }

    private static bool UsesBeamDebugInstructions(BeamReleaseBuildProfile? profile) =>
        HasReleaseCompileOption(profile, CompilerOptionNames.BeamDebugInfo)
        || profile?.RecordedDebugOptions?.Contains(Term.A(CompilerOptionNames.BeamDebugInfo)) == true;

    private static bool HasReleaseCompileOption(BeamReleaseBuildProfile? profile, string option) =>
        profile?.RecordedCompileOptions is { } options
            ? options.Contains(Term.A(option))
            : profile?.WarningOptions.Contains(option) == true;

    internal static string ModuleCode(ModuleDefinition module, string sourcePath, bool includeAttributes = true)
    {
        module = module with { SourceFilePath = sourcePath };
        string className = "ErlangModule_" + string.Concat(module.Name.Select(c => char.IsAsciiLetterOrDigit(c) || c == '_' ? c.ToString() : "_" + ((int)c).ToString("x4", CultureInfo.InvariantCulture)));

        return "// Generated from " + sourcePath.Replace("\n", " ") + "\n#nullable enable\nnamespace Erlang.Generated;\npublic static class " + className + "\n{\npublic static global::Erlang.Compiler.ModuleDefinition Definition {get;} = new(" + Quote(module.Name) + ",new (string Name,int Arity)[]{" + string.Join(',', module.DeclaredExports.Select(x => "(" + Quote(x.Name) + "," + x.Arity + ")")) + "},new global::Erlang.Compiler.FunctionDefinition[]{" + string.Join(
            ',',
            module.DeclaredFunctions.Select(f => "new global::Erlang.Compiler.FunctionDefinition(" + Quote(f.Name) + "," + f.Arity + "," + Clauses(f.Clauses) + ")")
        ) + "}" + (includeAttributes && module.Attributes.Count != 0 ? "," + Array(
            module.Attributes,
            attribute => ModuleAttributeCodeNames.Constructor + Quote(attribute.Name) + "," + TermCode(attribute.Value) + ")",
            "global::Erlang.Compiler.ModuleAttribute"
        ) : string.Empty) + ")" + NativeModuleInitializer(module, includeAttributes) + ";\npublic static void Register(global::Erlang.ModuleRegistry registry)=>Definition.Register(registry);" + (includeAttributes ? GeneratedSourcePreparationCodeNames190.Entry : string.Empty) + "\n}\n";
    }

    public static string Preprocess(string source, string path, string nullableContext = "enable")
    {
        // Roslyn supplies C# lexical boundaries, including comments, raw strings and interpolation.
        var tokens = SyntaxFactory.ParseTokens(source).Where(t => !t.IsKind(SyntaxKind.EndOfFileToken)).ToArray();
        var result = new StringBuilder();
        int copied = 0;
        for (int i = 0; i < tokens.Length; i++)
        {
            var token = tokens[i];
            if (token.SpanStart < copied)
                continue;
            if (token.Text is not (ErlangKeywords.Receive or ErlangKeywords.Case or ErlangKeywords.Fun or ErlangKeywords.If or ErlangKeywords.Begin or ErlangKeywords.Catch or ErlangKeywords.Try or ErlangKeywords.Maybe))
                continue;
            if (i == 0 || tokens[i - 1].Text is not ("=" or "{" or ";" or "return" or "=>"))
                continue;
            int following = token.Span.End;
            while (following < source.Length && char.IsWhiteSpace(source[following]))
                following++;
            if (following == source.Length || source[following] is '.' or ';' or '=' or ':' or ',')
                continue;
            if (token.Text == ErlangKeywords.If && !HasIfGuard(source[token.SpanStart..]))
                continue;
            if (token.Text is ErlangKeywords.Begin or ErlangKeywords.Catch or ErlangKeywords.Try or ErlangKeywords.Maybe && !HasBlockExpression(source[token.SpanStart..]))
                continue;
            // An ordinary C# call to a method named fun/receive must remain C#.
            if (token.Text == "receive" && source[following] == '(')
                continue;
            if (token.Text == "fun")
            {
                int depth = 0, close = -1;
                for (int n = i + 1; n < tokens.Length; n++)
                {
                    if (tokens[n].Text == "(")
                        depth++;
                    if (tokens[n].Text == ")" && --depth == 0)
                    {
                        close = n;
                        break;
                    }
                }
                if (close < 0 || close + 1 >= tokens.Length || tokens[close + 1].Text is not ("->" or "when"))
                    continue;
            }
            if (token.Text == "case")
            {
                bool hasOf = false;
                int depth = 0;
                // Roslyn treats Erlang '#' as directive trivia, hiding the map and 'of'.
                // Inspect this candidate with the Erlang lexer while retaining Roslyn's C# start boundary.
                List<Token> probe;
                try
                {
                    probe = Lexer.Scan(source[token.SpanStart..], true);
                }
                catch (CompileException)
                {
                    continue;
                }
                for (int n = 1; n < probe.Count; n++)
                {
                    string text = probe[n].Text;
                    if (probe[n].Kind is LexerTokenKinds.QuotedAtom or LexerTokenKinds.String)
                        continue;
                    if (depth == 0 && text is ";" or "}" or "->")
                        break;
                    if (depth == 0 && text == "of" && n > 1)
                    {
                        hasOf = true;
                        break;
                    }
                    if (text is "(" or "[" or "{")
                        depth++;
                    if (text is ")" or "]" or "}")
                        depth--;
                }
                if (!hasOf)
                    continue;
            }
            int start = token.SpanStart;
            var parser = new Parser(source[start..], true);
            Expr expression;
            try
            {
                expression = parser.ParseExpression();
                Semantics.Validate(expression);
            }
            catch (CompileException ex)
            {
                throw new CompileException(ex.Code, ex.Message, start + ex.Offset);
            }
            int end = start + parser.EndOffset;
            while (end < source.Length && char.IsWhiteSpace(source[end]))
                end++;
            if (end >= source.Length || source[end] != '.')
                throw new CompileException(CompilerDiagnosticCodes.EmbeddedExpression, HybridDiagnostics.MissingExpressionTerminator, end);
            end++;
            result.Append(source[copied..start]);
            result.Append("await global::Erlang.Compiler.Execution.EvaluateAsync(").Append(ExpressionCode(expression)).Append(", erlangProcess)");
            // '.' terminates an Erlang expression and maps to ';' for a C# statement/assignment.
            result.Append(';');
            int newlines = source[start..end].Count(c => c == '\n');
            result.Append('\n', newlines);
            copied = end;
        }
        result.Append(source[copied..]);
        string nullable = nullableContext switch
        {
            "enable" => "#nullable enable\n",
            "annotations" => "#nullable disable\n#nullable enable annotations\n",
            "warnings" => "#nullable disable\n#nullable enable warnings\n",
            _ => "#nullable disable\n"
        };

        return nullable + "#line 1 " + Quote(Path.GetFullPath(path)) + "\n" + result;
    }

    private static bool HasIfGuard(string source)
    {
        try
        {
            return new Parser(source, true).ParseExpression() is Expr.If;
        }
        catch (CompileException)
        {
            return false;
        }
    }

    private static bool HasBlockExpression(string source)
    {
        try
        {
            return new Parser(source, true).ParseExpression() is Expr.Block or Expr.Catch or Expr.Try or Expr.Maybe;
        }
        catch (CompileException)
        {
            return false;
        }
    }

    private static string NativeDefinitionCode(NativeRecordDefinition definition) => "new global::Erlang.NativeRecordDefinition(" + Quote(definition.Name) + "," + (definition.IsExported ? "true" : "false") + "," + Array(
        definition.Fields,
        field => "new global::System.Collections.Generic.KeyValuePair<global::Erlang.Atom,global::Erlang.Term?>(global::Erlang.Term.A(" + Quote(field.Key.Name) + ")," + (field.Value is null ? "null" : TermCode(field.Value)) + ")",
        "global::System.Collections.Generic.KeyValuePair<global::Erlang.Atom,global::Erlang.Term?>"
    ) + (definition.FieldTypes.Count == 0 ? string.Empty : "," + Array(
        definition.FieldTypes,
        field => "new global::Erlang.NativeRecordFieldType(global::Erlang.Term.A(" + Quote(field.Field.Name) + ")," + TermCode(field.Syntax) + "," + field.SourceOffset.ToString(CultureInfo.InvariantCulture) + ")",
        "global::Erlang.NativeRecordFieldType"
    )) + ")";

    private static string NativeModuleInitializer(ModuleDefinition module, bool includeLoadingMetadata)
    {
        var fields = new List<string>();
        if (includeLoadingMetadata && module.ScannedAtomNames.Count != 0)
            fields.Add(ModuleAtomCodeNames.Initializer + Array(module.ScannedAtomNames, Quote, ModuleAtomCodeNames.StringType));
        if (module.SourceFilePath is not null)
            fields.Add("SourceFilePath=" + Quote(module.SourceFilePath));
        if (module.NativeRecords.Count != 0)
            fields.Add("NativeRecords=" + Array(module.NativeRecords, NativeDefinitionCode, "global::Erlang.NativeRecordDefinition"));
        if (!module.CallBindings.IsEmpty)
            fields.Add(SourceCallBindingCode.Emit(module.CallBindings));
        if (module.DeclaredNifs is { } nifs)
            fields.Add(NifDeclarationCodeNames.Initializer + string.Join(',', nifs.Select(value => "(" + Quote(value.Name) + "," + value.Arity + ")")) + "}");

        return fields.Count == 0 ? string.Empty : "{" + string.Join(',', fields) + "}";
    }

    private static string NativeExpressionCode(NativeRecordExpression expression) => "new global::Erlang.Compiler.NativeRecordExpression(global::Erlang.Compiler.NativeRecordOperation." + expression.Operation + "," + Quote(expression.Module) + "," + (expression.Name is null ? "null" : Quote(expression.Name)) + "," + Quote(expression.Caller) + "," + (expression.External ? "true" : "false") + "," + Optional(expression.Value) + "," + Array(
        expression.Fields,
        field => "new global::Erlang.Compiler.RecordField(" + Quote(field.Name) + "," + ExpressionCode(field.Value) + ")",
        "global::Erlang.Compiler.RecordField"
    ) + ")" + (expression.Declaration is null ? string.Empty : "{Declaration=" + NativeDefinitionCode(expression.Declaration) + "}");

    private static string NativePatternCode(NativeRecordPattern pattern) => "new global::Erlang.Compiler.NativeRecordPattern(" + Quote(pattern.Module) + "," + (pattern.Name is null ? "null" : Quote(pattern.Name)) + "," + Quote(pattern.Caller) + "," + (pattern.External ? "true" : "false") + "," + Array(
        pattern.Fields,
        field => "new global::Erlang.Compiler.NativeRecordPatternField(" + Quote(field.Name) + "," + PatternCode(field.Value) + ")",
        "global::Erlang.Compiler.NativeRecordPatternField"
    ) + ")";
}
