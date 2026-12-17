using Erlang.Compiler;

namespace Erlang.Tests;

internal static class BeamTransformLocationChecks
{
    internal const string TestName = "compiler/beam/parse-transform-info-selects-annotation-locations";
    private const string LocationError = "A selected parse transform received the wrong annotation locations.";

    internal static async Task Run()
    {
        const string module = "location_transform";
        const string source = """
            -module(location_transform).
            -export([parse_transform_info/0,parse_transform/2]).
            parse_transform_info() -> #{error_location => line}.
            parse_transform(Forms, _) -> Forms.
            """;

        Term Forms(Term location) => Term.List(
            Term.Tuple(
                Term.A("attribute"),
                location,
                Term.A("module"),
                Term.A("sample")
            ),
            Term.Tuple(Term.A("eof"), location)
        );
        Term lines = Forms(Term.I(4));
        Term columns = Forms(Term.Tuple(Term.I(4), Term.I(6)));
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        foreach (string location in new[] { "line", "column" })
        {
            byte[] image = CodeGeneration.CompileBeamModule(
                source.Replace("=> line", "=> " + location, StringComparison.Ordinal),
                module + ".erl"
            );
            var selection = new RuntimeLibrarySelection([RuntimeModuleSelection.Beam(module, image)]);
            Term transformed = await BeamParseTransformRunner.InvokeAsync(
                selection,
                module,
                columns,
                Nil.Value,
                RuntimeNativePrimitives.None,
                deadline.Token
            );
            if (!transformed.Equals(location == "line" ? lines : columns))
            {
                throw new InvalidOperationException(LocationError);
            }
        }
    }
}
