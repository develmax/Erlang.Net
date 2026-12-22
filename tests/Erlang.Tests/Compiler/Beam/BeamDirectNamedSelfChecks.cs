using System.Text;
using Erlang.Compiler;

namespace Erlang.Tests;

internal static class BeamDirectNamedSelfChecks
{
    internal const string TestName = "compiler/beam/named-self-materializes-only-on-value-use";
    private const string Module = "beam_direct_named_self";
    private const string Fixture = Module + ".erl";
    private const string SelfCreation = "The named recursion body did not preserve its self-value materialization contract.";
    private const string ChangedResult = "The named closure changed its recursion, scope or exception behavior.";

    internal static async Task Run()
    {
        string source = Encoding.UTF8.GetString(BeamModuleEmissionChecks.Read(Fixture));
        byte[] image = CodeGeneration.CompileBeamModule(source, Fixture);
        BeamOtpImageChecks.Require(image, "0ab1be9affd0dede291c71826bc1d09c26eceb10acb27f661168ff048161ce04");
        BeamLinkedCode code = BeamLinkedCodeReader.ReadUnbound(image);
        var lambdas = code.Lambdas.ToArray();
        string[] direct = ["direct", "captured", "outer_shadow", "nested_shadow", "protected"];
        string[] escaped = ["self_escape", "nested_capture", "dynamic", "wrong_arity"];
        foreach (string name in direct.Concat(escaped))
        {
            var function = code.Functions.Single(function =>
                function.Name.StartsWith("-" + name + "/", StringComparison.Ordinal)
                && function.Name.Contains("-Loop/1-", StringComparison.Ordinal));
            int lambda = Array.FindIndex(lambdas, candidate => candidate.Label == function.EntryLabel);
            // A direct recursive call needs neither a FunT entry nor a closure.
            // The actual escaping cases must have both.
            if ((lambda >= 0) != escaped.Contains(name))
            {
                throw new InvalidOperationException(SelfCreation + " " + name);
            }

            bool createsSelf = code.Instructions.Skip(function.FirstInstructionIndex)
                .Take(function.EndInstructionIndex - function.FirstInstructionIndex)
                .Any(instruction => instruction.Definition.Name == BeamLambdaNames.Create
                    && instruction.Operands[0].Value == lambda);
            if (createsSelf != escaped.Contains(name))
            {
                throw new InvalidOperationException(SelfCreation + " " + name);
            }
        }

        CheckProtectedArity(code);

        await using var runtime = new ProcessRuntime();
        var module = BeamModule.Prepare(image);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term one = Term.A("one");
            Term done = Term.A("done");
            Term values = Term.List(one, one);
            (string Function, Term[] Arguments, Term Expected)[] cases =
            [
                ("direct", [values], done),
                ("captured", [values, one], values),
                ("outer_shadow", [values, one], Term.Tuple(one, done)),
                ("nested_shadow", [one], Term.Tuple(one, Term.A("value"))),
                ("protected", [Term.List(one)], Term.Tuple(Term.A("ok"), done)),
                ("protected", [Term.List(one, Term.A("signal"))], Term.A("recovered")),
                ("self_escape", [values], Term.A("true")),
                ("nested_capture", [values], Term.A("true")),
                ("dynamic", [Term.List(Nil.Value)], done),
                ("wrong_arity", [], Term.A("caught"))
            ];
            foreach (var (function, arguments, expected) in cases)
            {
                if (!expected.Equals(await module.Invoke(context, function, arguments)))
                {
                    throw new InvalidOperationException(ChangedResult + " " + function);
                }
            }

            return Nil.Value;
        });
    }

    private static void CheckProtectedArity(BeamLinkedCode code)
    {
        var function = code.Functions.Single(candidate =>
            candidate.Name.StartsWith("-wrong_arity/", StringComparison.Ordinal));
        var body = code.Instructions.ToArray();
        int pc = Array.FindIndex(
            body,
            function.FirstInstructionIndex,
            function.EndInstructionIndex - function.FirstInstructionIndex,
            instruction => instruction.Definition.Name == BeamLambdaNames.Call
        );
        if (pc < 0 || !BeamLambdaArityProof.AlwaysFails(code, function, pc))
        {
            throw new InvalidOperationException(SelfCreation);
        }

        // Replacing the call arity with the actual fun arity would permit
        // normal fall-through into a handler. Admission must still reject it.
        var operands = body[pc].Operands.ToArray();
        operands[1] = operands[1] with { Value = 1 };
        body[pc] = body[pc] with { Operands = operands };
        var returning = code with { Instructions = body };
        if (BeamLambdaArityProof.AlwaysFails(returning, function, pc))
        {
            throw new InvalidOperationException(SelfCreation);
        }

        try
        {
            BeamFrameValidation.Validate(
                returning,
                function,
                new Dictionary<int, BeamReceivePlan>(),
                false,
                _ => { }
            );
        }
        catch (InvalidDataException error) when (error.Message == BeamOnLoadDiagnostics.Frame)
        {
            return;
        }

        throw new InvalidOperationException(SelfCreation);
    }
}
