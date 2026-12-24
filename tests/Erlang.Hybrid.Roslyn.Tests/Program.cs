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
