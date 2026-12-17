using Erlang.Compiler;
using Erlang.Compiler.Passes;

namespace Erlang.Tests;

internal static class BeamCompilerInputChecks
{
    internal const string TestName = "compiler/beam/pins-opened-inputs-and-folds-closed-literal-bits";
    private const string Mismatch = "The generated pass changed the value or timing of a bit construction.";
    private const string MissingInput = "A transitive input was not read from the verified build tree.";

    internal static Task Run()
    {
        CheckLiterals();
        CheckFiles();

        return Task.CompletedTask;
    }

    private static void CheckLiterals()
    {
        var literal = new Expr.Literal(Term.I(65));
        var byteField = new BitSegment(literal, null);
        var scalar = new BitSegment(new Expr.Literal(Term.I(0x1f600)), null, Type: BitSegmentTypes.Utf8);
        if (BitConstruction.TryCreateLiteral(new Expr.Bits([byteField, scalar])) is not { } result
            || !result.Equals(new BitString("A😀"u8.ToArray())))
        {
            throw new InvalidOperationException(Mismatch);
        }

        BitSegment[] deferred =
        [
            byteField with { Value = new Expr.Variable("X") },
            byteField with { Size = new Expr.Variable("N") },
            byteField with { Endian = BitByteOrders.Native },
            scalar with { Value = new Expr.Literal(Term.I(0x110000)) }
        ];
        foreach (BitSegment field in deferred)
        {
            if (BitConstruction.TryCreateLiteral(new Expr.Bits([byteField, field])) is not null)
            {
                throw new InvalidOperationException(Mismatch);
            }
        }
    }

    private static void CheckFiles()
    {
        var temp = Directory.CreateTempSubdirectory("compiler-inputs-");
        try
        {
            string source = temp.CreateSubdirectory("src").FullName;
            string headers = temp.CreateSubdirectory("include").FullName;
            string path = Path.Combine(source, "nested_input.erl");
            var pinned = new Dictionary<string, string>
            {
                [path] = """
                    -module(nested_input).
                    -moduledoc({file,"description.md"}).
                    -include("outer_input.hrl").
                    -export([value/0]).
                    value() -> ?VALUE.
                    """,
                [Path.Combine(source, "description.md")] = "Probe documentation",
                [Path.Combine(headers, "outer_input.hrl")] = "-include(\"nested_value.hrl\").",
                [Path.Combine(headers, "nested_value.hrl")] = "-define(VALUE, 42)."
            };
            foreach (var (input, text) in pinned)
            {
                File.WriteAllText(input, text + "\n");
            }

            var visited = new HashSet<string>();
            var resolver = new BeamIncludeResolver(null, [headers], mainPhysicalPath: path)
            {
                VerifyInput = (file, bytes) =>
                {
                    if (!pinned.TryGetValue(file, out string? text)
                        || System.Text.Encoding.UTF8.GetString(bytes.Span) != text + "\n")
                    {
                        throw new InvalidDataException(file);
                    }

                    visited.Add(file);
                }
            };
            var module = BeamPassCompiler.ReadManagedModule(path, resolver, null);
            if (!visited.SetEquals(pinned.Keys) || !module.DeclaredExports.Contains(("value", 0)))
            {
                throw new InvalidOperationException(MissingInput);
            }

            string shadow = Path.Combine(source, "outer_input.hrl");
            File.WriteAllText(shadow, "-define(VALUE, 0).\n");
            try
            {
                BeamPassCompiler.ReadManagedModule(path, resolver, null);
            }
            catch (InvalidDataException error) when (error.Message == shadow)
            {
                return;
            }

            throw new InvalidOperationException(MissingInput);
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }
}
