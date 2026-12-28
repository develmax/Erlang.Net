using System.Text.Json;
using N = DirectOtpNames;
using D = DirectOtpDiagnostics;
using T = DirectOtpTraversalNames;

internal static class DirectOtpInspection
{
    private enum Step
    {
        Input,
        Source,
        Emission,
        Emitted
    }

    private const string Node = "node";
    private const string Line = "line";
    private const int MaximumMessage = 360;

    // Preserve structural evidence when the normal, fail-closed generator
    // refuses an AST. The production exception type and message stay intact.
    internal static InvalidDataException Describe(InvalidDataException error, object node)
    {
        if (node is not object[] { Length: >= 2 } form || form[0] is not string tag)
            return error;
        string kind = form.Length > 2 && tag is N.Attribute or T.Operator && form[2] is string operation
            ? tag + " " + operation
            : tag;
        error.Data[Node] = kind;
        if (form[1] is long line)
            error.Data[Line] = line;
        else if (form[1] is object[] position && position is [long row, _])
            error.Data[Line] = row;

        return error;
    }

    // Run exactly the input validator, source reader and emitter used by
    // the compiler profile. One fresh emitter per candidate. No output file,
    // module registration, BEAM preparation or source execution is involved.
    internal static int Run(string root, string plan)
    {
        var data = JsonSerializer.Deserialize<DirectOtpPlan>(File.ReadAllBytes(plan));
        if (data is not { Otp: N.Version, Commit: N.Revision, Modules.Length: > 0 }
            || data.Modules.Select(item => item.Module).Distinct(StringComparer.Ordinal).Count() != data.Modules.Length)
            throw new InvalidDataException(D.Pin);
        foreach (var input in data.Modules)
            Inspect(Path.GetFullPath(root), data, input);

        return 0;
    }

    private static void Inspect(string root, DirectOtpPlan data, DirectOtpPlan.Input input)
    {
        var stage = Step.Input;
        try
        {
            DirectOtpPlan.Validate(data with { Modules = [input] }, DirectOtpProfile.Compiler);
            stage = Step.Source;
            var source = new DirectOtpSource(input, DirectOtpProfile.Compiler);
            source.Read(root);
            stage = Step.Emission;
            var emitter = new DirectOtpEmitter();
            emitter.Emit(source);
            var body = emitter.CompilerModules.Single();
            var closure = body.Closure ?? throw new InvalidDataException(D.Failure);
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                input.Module,
                Stage = Step.Emitted.ToString(),
                body.GeneratedSha256,
                closure.RequiredModules,
                Public = body.Functions.Length,
                Private = closure.PrivateFunctions.Length
            }));
        }
        catch (Exception error) when (error is InvalidDataException or ArgumentException or InvalidOperationException or NotSupportedException)
        {
            string detail = error.Message.ReplaceLineEndings(" ").Replace(root, ".", StringComparison.OrdinalIgnoreCase);
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                input.Module,
                Stage = stage.ToString(),
                Type = error.GetType().Name,
                Node = error.Data[Node],
                Line = error.Data[Line],
                Detail = detail[..Math.Min(detail.Length, MaximumMessage)]
            }));
        }
    }
}
