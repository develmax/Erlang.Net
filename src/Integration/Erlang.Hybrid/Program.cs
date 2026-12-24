using Erlang.Compiler;
using Erlang.Hybrid;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

var manifest = File.ReadAllLines(args.Single()).Select(line => line.Split('|')).ToArray();
var options = new CSharpParseOptions(LanguageVersion.Latest, preprocessorSymbols: manifest.Where(m => m.Length == 1).Select(m => m[0]));
var references = manifest.Where(m => m[0] == "R").Select(m => MetadataReference.CreateFromFile(m[1]));
var trees = manifest.Where(m => m[0] == "C" && File.Exists(m[1])).Select(m => CSharpSyntaxTree.ParseText(File.ReadAllText(m[1]), options, m[1])).ToList();
var inputs = new List<(SyntaxTree Tree, string Source, Island[] Blocks, string Output)>();
string path = "";
string source = "";
try
{
    foreach (var input in manifest.Where(m => m[0] == "E"))
    {
        path = input[1];
        source = File.ReadAllText(path);
        var blocks = Island.Scan(source, options).ToArray();
        var mask = source.ToCharArray();
        foreach (var block in blocks)
        {
            for (int i = block.Start; i < block.End; i++)
                if (mask[i] is not ('\r' or '\n'))
                    mask[i] = ' ';
            mask[block.Start] = '0';
        }
        var tree = CSharpSyntaxTree.ParseText(new string(mask), options, path);
        trees.Add(tree);
        inputs.Add((tree, source, blocks, input[2]));
    }

    var compilation = CSharpCompilation.Create("Inline", trees, references);
    foreach (var item in inputs)
    {
        path = item.Tree.FilePath;
        source = item.Source;
        var model = compilation.GetSemanticModel(item.Tree);
        var text = SourceText.From(source);
        var changes = item.Blocks.Select(block => new TextChange(
            TextSpan.FromBounds(block.Start, block.End),
            Translation.Generate(block, model) + new string('\n', source[block.Start..block.End].Count(c => c == '\n'))
        ));
        string digest = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path)));
        string result = $"#pragma checksum \"{path}\" \"{{8829d00f-11b8-4213-878b-770e8597ac16}}\" \"{digest}\"\n" +
            $"#nullable enable\n#line 1 \"{path}\"\n" + text.WithChanges(changes);
        Directory.CreateDirectory(Path.GetDirectoryName(item.Output)!);
        BindingMap.Save(
            item.Output + ".map.json",
            model,
            source,
            item.Blocks
        );
        if (!File.Exists(item.Output) || result != File.ReadAllText(item.Output))
            File.WriteAllText(item.Output, result);
    }

    return 0;
}
catch (CompileException error)
{
    var point = SourceText.From(source).Lines.GetLinePosition(Math.Clamp(error.Offset, 0, source.Length));
    Console.Error.WriteLine($"{path}({point.Line + 1},{point.Character + 1}): error {error.Code}: {error.Message}");

    return 1;
}
