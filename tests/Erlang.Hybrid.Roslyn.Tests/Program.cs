using Erlang.Net.Editing;
using Microsoft.CodeAnalysis.Completion;
using System.Text.RegularExpressions;
using Erlang.Net.VisualStudio;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

const string sample = "examples/InlineErlang/";
var source = File.ReadAllText(sample + "Program.cs");
var holes = Regex.Matches(source, @"\berl\s*\{[^{}]*\}").Select(m => (m.Index, m.Index + m.Length)).ToArray();
if (holes.Length != 5) throw new Exception("Expected the five blocks in the sample.");
var masked = HostProjection.Mask(source, holes);
if (masked.Length != source.Length || masked.Contains("@numbers") ||
    source.Where((c, i) => c is '\r' or '\n' && c != masked[i]).Any())
    throw new Exception("Host offsets changed.");

using var workspace = new AdhocWorkspace();
var project = workspace.AddProject("Mixed", LanguageNames.CSharp)
    .WithCompilationOptions(new CSharpCompilationOptions(OutputKind.ConsoleApplication))
    .AddMetadataReferences(new[] { typeof(object), typeof(Console), typeof(Enumerable) }
        .Select(t => t.Assembly.Location).Distinct().Select(path => MetadataReference.CreateFromFile(path)));
project = project.AddDocument("Globals.cs", "global using System; global using System.Collections.Generic; global using System.Linq;").Project;
project = project.AddDocument("Order.cs", File.ReadAllText(sample + "Order.cs")).Project;
project = project.AddDocument("Calculator.cs", File.ReadAllText(sample + "Calculator.cs")).Project;
var document = project.AddDocument("Program.cs", SourceText.From(source));
var tokens = await HostProjection.ClassifyAsync(document, masked, CancellationToken.None);
void Expect(string name, string kind, string fragment)
{
    int start = source.IndexOf(fragment, StringComparison.Ordinal) + fragment.IndexOf(name, StringComparison.Ordinal);
    if (!tokens.Any(t => t.Start == start && t.Length == name.Length && t.Kind == kind))
        throw new Exception($"Expected {kind} for {name} at {start}. Found {string.Join(", ", tokens.Where(t => t.Start == start).Select(t => t.Kind))}");
}

Expect("List", "class name", "List<int>");
Expect("numbers", "local name", "numbers =");
Expect("Console", "class name", "Console.WriteLine(total)");
Expect("WriteLine", "method name", "WriteLine(total)");
Expect("total", "local name", "WriteLine(total)");
Expect("x", "parameter name", "x => x");
Expect("Calculator", "class name", "Calculator.Sum");
Expect("Sum", "method name", "Calculator.Sum");
if ((await document.GetTextAsync()).ToString() != source) throw new Exception("Original document changed.");
Console.WriteLine("PASS Roslyn type, method, parameter and local colors across five inline blocks.");

var projection = document.WithText(SourceText.From(masked));
var model = await projection.GetSemanticModelAsync() ?? throw new Exception("Missing model.");
var consolePosition = source.IndexOf("Console.", StringComparison.Ordinal) + "Console.".Length;
var members = MixedSymbols.Query(
    model,
    consolePosition,
    "",
    -1,
    CancellationToken.None
).ToArray();
if (CompletionService.GetService(projection) == null) throw new Exception("Missing Roslyn completion service.");
var completions = await HostProjection.CompleteAsync(
    projection,
    consolePosition,
    members,
    CancellationToken.None
);
if (!completions.Any(h => h.Name == "WriteLine" && h.Detail.Contains("Console.WriteLine"))) throw new Exception("Missing WriteLine.");
var captures = MixedSymbols.Query(
    model,
    holes[0].Index,
    "@nu",
    3,
    CancellationToken.None
).ToArray();
if (!captures.Any(h => h.Name == "numbers") || captures.Any(h => h.Name is "squares" or "orders"))
    throw new Exception("Incorrect capture scope.");
var properties = MixedSymbols.Query(
    model,
    holes[2].Index,
    "[O. || O <- @orders]",
    3,
    CancellationToken.None
);
if (!properties.Any(h => h.Name == "IsPaid")) throw new Exception("Missing Order property.");
Console.WriteLine("PASS Roslyn completion service, scoped captures and element properties.");
var hover = MixedSymbols.Hover(model, consolePosition + "WriteLine".Length, CancellationToken.None);
if (hover.Length != 1 || !hover[0].Detail.Contains("WriteLine")) throw new Exception("Missing C# hover.");
Console.WriteLine("PASS C# hover on a method invocation.");
