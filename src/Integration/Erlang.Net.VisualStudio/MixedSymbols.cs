#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Erlang.Net.Editing;

internal sealed class Hint(string name, string kind, string detail)
{
    public string Name { get; } = name;
    public string Kind { get; } = kind;
    public string Detail { get; } = detail;
}

// Both editors use UTF-16 offsets into the current, unsaved document.
internal static class MixedSymbols
{
    private static readonly string[] Keywords =
        "receive after case of when begin end fun if andalso orelse div rem not and or try catch throw true false".Split(' ');

    internal static IEnumerable<Hint> Guest(string body, int cursor, Func<string, IEnumerable<Hint>> catalog)
    {
        var prefix = body.Substring(0, cursor);
        var remote = Regex.Match(prefix, @"\b([a-z]\w*):\w*$");
        if (remote.Success) return catalog(remote.Groups[1].Value);

        return Keywords.Select(k => new Hint(k, "Keyword", "Erlang keyword"))
            .Concat(Regex.Matches(body, @"(?<![@\w])[A-Z]\w*").Cast<Match>()
                .Select(m => m.Value).Distinct().Select(v => new Hint(v, "Variable", "Erlang variable")))
            .Concat(catalog(""));
    }

    internal static bool NeedsModel(string body, int cursor) =>
        Regex.IsMatch(body.Substring(0, cursor), @"(?:@|\b[A-Z]\w*\.)\w*$");

    private static ITypeSymbol? TypeOf(ISymbol symbol) => symbol switch
    {
        ILocalSymbol local => local.Type,
        IParameterSymbol parameter => parameter.Type,
        IPropertySymbol property => property.Type,
        IFieldSymbol field => field.Type,
        _ => null
    };

    private static bool Visible(ISymbol symbol, int position) =>
        symbol.CanBeReferencedByName && !symbol.IsImplicitlyDeclared &&
        (!(symbol is ILocalSymbol) || symbol.DeclaringSyntaxReferences.All(r => r.Span.Start < position));

    internal static Hint[] Hover(SemanticModel model, int position, CancellationToken cancellation)
    {
        var root = model.SyntaxTree.GetRoot(cancellation);
        if (position <= 0 || position > root.FullSpan.End) return Array.Empty<Hint>();
        var token = root.FindToken(position - 1);
        var node = token.Parent;
        if (node == null || token.Span.End != position) return Array.Empty<Hint>();
        var symbol = model.GetSymbolInfo(node, cancellation).Symbol ?? model.GetDeclaredSymbol(node, cancellation);
        if (symbol == null || symbol.Name != token.ValueText) return Array.Empty<Hint>();

        return new[] { new Hint(symbol.Name, symbol.Kind.ToString(), symbol.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)) };
    }

    internal static IEnumerable<Hint> Query(
        SemanticModel model,
        int position,
        string body,
        int cursor,
        CancellationToken cancellation
    )
    {
        var tree = model.SyntaxTree;
        var root = tree.GetRoot(cancellation);
        if (position < 0 || position > root.FullSpan.End) return Array.Empty<Hint>();
        IEnumerable<ISymbol> symbols;
        if (cursor >= 0)
        {
            var member = Regex.Match(body.Substring(0, cursor), @"\b([A-Z]\w*)\.\w*$");
            var locals = model.LookupSymbols(position).Where(s => Visible(s, position) && TypeOf(s) != null &&
                !(s is ILocalSymbol && s.DeclaringSyntaxReferences.Any(r => r.Span.Contains(position))));
            if (!member.Success) symbols = locals;
            else
            {
                // The selector may precede its generator, e.g. [O.Id || O <- @orders].
                var generator = Regex.Match(body, @"\b" + Regex.Escape(member.Groups[1].Value) + @"\s*<-\s*@(\w+)");
                var capture = locals.FirstOrDefault(s => s.Name == generator.Groups[1].Value);
                if (capture == null) return Array.Empty<Hint>();
                var sequence = TypeOf(capture)!;
                var element = (sequence as IArrayTypeSymbol)?.ElementType ??
                    sequence.AllInterfaces.Concat(new[] { sequence as INamedTypeSymbol })
                        .FirstOrDefault(i => i?.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T)
                        ?.TypeArguments[0];
                if (element == null) return Array.Empty<Hint>();
                symbols = model.LookupSymbols(position, element).Where(s => !s.IsStatic && (s is IFieldSymbol || s is IPropertySymbol));
            }
        }
        else
        {
            int start = position;
            var text = tree.GetText(cancellation);
            while (start > 0 && (char.IsLetterOrDigit(text[start - 1]) || text[start - 1] == '_')) start--;
            if (start > 0 && text[start - 1] == '.')
            {
                var access = root.FindToken(start - 1).Parent as MemberAccessExpressionSyntax;
                if (access == null) return Array.Empty<Hint>();
                var target = model.GetSymbolInfo(access.Expression, cancellation).Symbol;
                var container = target as INamespaceOrTypeSymbol ?? model.GetTypeInfo(access.Expression, cancellation).Type;
                if (container == null) return Array.Empty<Hint>();
                symbols = model.LookupSymbols(start, container, includeReducedExtensionMethods: true)
                    .Where(s => target is INamespaceSymbol || s.IsStatic == (target is INamedTypeSymbol));
            }
            else symbols = model.LookupSymbols(position);
        }

        return symbols.Where(s => Visible(s, position)).GroupBy(s => s.Name)
            .Select(group =>
            {
                cancellation.ThrowIfCancellationRequested();
                var first = group.First();

                return new Hint(
                    first.Name,
                    first.Kind.ToString(),
                    string.Join("\n", group.Take(8).Select(s =>
                    s.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)))
                );
            });
    }
}
