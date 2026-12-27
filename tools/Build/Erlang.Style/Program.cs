using System.Text;

if (args.Length != 2 || args[0] is not ("--write" or "--check"))
{
    Console.Error.WriteLine(StyleDiagnostics.Usage);

    return 2;
}

string root = Path.GetFullPath(args[1]);
int changed = 0;
foreach (string directory in new[] { "src", "tools", "tests", "benchmarks", "examples" })
{
    foreach (string path in Directory.EnumerateFiles(Path.Combine(root, directory), "*.cs", SearchOption.AllDirectories))
    {
        string relative = Path.GetRelativePath(root, path).Replace('\\', '/');
        // Roslyn cannot format embedded Erlang before the hybrid build step.
        if (relative.Split('/').Any(part => part is "bin" or "obj") ||
            relative is "examples/HelloHybrid/Program.cs" or
                "examples/Embedding/AutomaticProcess/Program.cs" or
                "examples/Embedding/DirectExpression/Program.cs" or
                "examples/Embedding/DirectReceive/Program.cs" or
                "examples/Embedding/ExplicitProcess/Program.cs" or
                "examples/Embedding/InlineList/Program.cs" or
                "examples/InlineErlang/Program.cs" or
                "examples/InlineProcesses/Program.cs" or
                "examples/InlineProcesses/CaptureChecks.cs" or
                "tests/Erlang.Hybrid.Tests/Program.cs" or
                "examples/HybridBasics/Expression.cs" or
                "examples/HybridBasics/OneMessage.cs" or
                "examples/HybridBasics/Greeting.cs")
            continue;

        string original = File.ReadAllText(path);
        string formatted = SourceLayout.Apply(original);
        if (original == formatted)
            continue;

        changed++;
        if (args[0] == "--write")
            File.WriteAllText(path, formatted, new UTF8Encoding(false));
        else
            Console.Error.WriteLine(relative);
    }
}

Console.WriteLine($"Source layout: {changed} files {(args[0] == "--write" ? "updated" : "need formatting")}");
return args[0] == "--write" || changed == 0 ? 0 : 1;
