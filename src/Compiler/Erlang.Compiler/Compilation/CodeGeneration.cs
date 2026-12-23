using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Erlang.Compiler;

public static partial class CodeGeneration
{
    public static string TermCode(Term term) => ModuleRepresentation.TermCode(term);

    public static string ExpressionCode(Expr expression) => ModuleRepresentation.ExpressionCode(expression);

    internal static string ModuleCode(ModuleDefinition module, string sourcePath, bool includeAttributes = true)
        => ModuleRepresentation.ModuleCode(module, sourcePath, includeAttributes);

    public static string CompileModule(string source, string sourcePath)
    {
        var module = new Parser(source).ParseModule();

        return ModuleCode(module with { SourceFilePath = sourcePath }, sourcePath);
    }

    public static byte[] CompileBeamModule(string source, string sourcePath) =>
        Passes.BeamPassCompiler.Compile(
            sourcePath,
            source,
            null,
            null
        );

    public static (string? Clr, byte[]? Beam, IReadOnlyList<(string Name, int Arity)> Exports) CompileDebugFile(
        string path,
        ErlangDebugMap map,
        bool clr,
        bool beam,
        string? libraries,
        IReadOnlyList<string> includes
    )
    {
        path = Path.GetFullPath(path);
        var resolver = IncludeResolver(
            path,
            libraries,
            includes,
            null
        );
        resolver.DebugMap = map;
        string? source = null;
        IReadOnlyList<(string Name, int Arity)> exports = [];
        if (clr)
        {
            var module = Passes.BeamPassCompiler.ReadManagedModule(path, resolver, null) with { SourceFilePath = path };
            if (Path.GetFileNameWithoutExtension(path) != module.Name)
                throw new NotSupportedException(BeamEmissionFormat.ModuleFileMismatch);
            exports = module.Exports;
            source = ModuleCode(module, path);
        }

        return (source, beam ? Passes.BeamPassCompiler.Compile(
            path,
            null,
            resolver,
            null
        ) : null, exports);
    }

    public static byte[] CompileBeamFile(
        string sourcePath,
        string? otpLibraryDirectory = null,
        IReadOnlyList<string>? includeDirectories = null,
        BeamReleaseBuildProfile? buildProfile = null
    )
    {
        sourcePath = Path.GetFullPath(sourcePath);

        return Passes.BeamPassCompiler.Compile(
            sourcePath,
            null,
            IncludeResolver(
                sourcePath,
                otpLibraryDirectory,
                includeDirectories,
                buildProfile
            ),
            buildProfile
        );
    }

    private static BeamIncludeResolver IncludeResolver(
        string sourcePath,
        string? otpLibraryDirectory,
        IReadOnlyList<string>? includeDirectories,
        BeamReleaseBuildProfile? buildProfile
    ) => new(
        otpLibraryDirectory,
        includeDirectories?.Select(Path.GetFullPath).ToArray() ?? [],
        buildProfile?.RecordedIncludeSearchDirectories,
        buildProfile?.IncludePathMap,
        sourcePath,
        useEnvironment: buildProfile is null
    );

    internal static Task<byte[]> CompileWithTransformsAsync(
        string sourcePath,
        string? otpLibraryDirectory,
        IReadOnlyList<string>? includeDirectories,
        BeamReleaseBuildProfile? profile,
        string? singleTransform,
        Func<string, Term, Term, Task<Term>?> invoke,
        CancellationToken cancellation
    )
    {
        cancellation.ThrowIfCancellationRequested();
        string path = Path.GetFullPath(sourcePath);

        return Passes.BeamPassCompiler.CompileHosted(
            path,
            IncludeResolver(
                path,
                otpLibraryDirectory,
                includeDirectories,
                profile
            ),
            profile,
            singleTransform,
            invoke,
            cancellation
        );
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

        return nullable + "#line 1 " + JsonSerializer.Serialize(Path.GetFullPath(path)) + "\n" + result;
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
}
