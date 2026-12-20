using Microsoft.CodeAnalysis;
using System.Text.RegularExpressions;
using System.Globalization;

[Generator]
public sealed class ListGenerator : IIncrementalGenerator
{
    private static readonly DiagnosticDescriptor Unsupported = new(
        "PURE001",
        "Unsupported list query",
        "Expected query:run/1 with [X * Int32 || X <- Xs, X > Int32] or =:=. Use explicit runtime for other expressions",
        "Pure",
        DiagnosticSeverity.Error,
        true
    );

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var files = context.AdditionalTextsProvider
            .Where(file => file.Path.EndsWith(".erl", StringComparison.OrdinalIgnoreCase))
            .Select((file, token) => (file.Path, Source: file.GetText(token)?.ToString() ?? ""));
        context.RegisterSourceOutput(
            files,
            (output, file) =>
        {
            var match = Regex.Match(
                file.Source,
                @"\A\s*-module\(query\)\.\s+-export\(\[run/1\]\)\.\s+run\(Xs\)\s*->\s*" +
                @"\[X\s*\*\s*(-?[0-9]+)\s*\|\|\s*X\s*<-\s*Xs\s*,\s*X\s*(>|=:=)\s*(-?[0-9]+)\s*\]\.\s*\z",
                RegexOptions.CultureInvariant
            );
            if (!match.Success ||
                !int.TryParse(match.Groups[1].Value, CultureInfo.InvariantCulture, out var factor) ||
                !int.TryParse(match.Groups[3].Value, CultureInfo.InvariantCulture, out var threshold))
            {
                output.ReportDiagnostic(Diagnostic.Create(Unsupported, Location.Create(file.Path, default, default)));

                return;
            }

            var op = match.Groups[2].Value == ">" ? ">" : "==";
            output.AddSource(
                "Query.g.cs",
                FormattableString.Invariant($$"""
                public static class Query
                {
                    public static System.Collections.Generic.List<int> Run(System.Collections.Generic.List<int> input)
                    {
                        System.ArgumentNullException.ThrowIfNull(input);
                        var result = new System.Collections.Generic.List<int>();
                        foreach (int x in input)
                            if (x {{op}} {{threshold}})
                                result.Add(checked(x * {{factor}}));

                        return result;
                    }
                }
                """)
            );
        }
        );
    }
}
