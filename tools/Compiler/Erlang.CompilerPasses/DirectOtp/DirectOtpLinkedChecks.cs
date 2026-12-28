using Erlang.Compiler.Passes;
using N = DirectOtpNames;
using D = DirectOtpDiagnostics;
using F = DirectOtpFixtures;
using L = DirectOtpLinkedFixtures;

internal static class DirectOtpLinkedChecks
{
    internal static int Run(string root, DirectOtpPlan plan)
    {
        var fixture = plan.Modules.First() with { Module = F.Module, Exports = [F.Export], StackFile = F.Module + N.ErlangExtension };

        void Check(string source, string[] imports, bool reject)
        {
            var parsed = BeamPassCompiler.AnalyzeSource(
                Path.Combine(root, F.Module + N.ErlangExtension),
                F.Source + source + "\n",
                (_, _, _) => null
            );
            if (parsed.Lint is not object[] { Length: 2 } lint || lint[0] is not N.Success)
                throw new InvalidDataException(D.Lint + source);
            var input = new DirectOtpSource(fixture with { Imports = imports }, DirectOtpProfile.Linked);
            var forms = Pass_erl_internal.Run_add_predefined_functions_1(parsed.Forms);
            try
            {
                input.ReadForms(forms);
                var emitter = new DirectOtpEmitter();
                emitter.Emit(input);
                emitter.EmitShared();
            }
            catch (InvalidDataException) when (reject)
            {
                return;
            }

            if (reject)
                throw new InvalidOperationException(D.Rejected + source);
        }

        Check(L.Valid, [L.StartChild], false);
        foreach (var test in L.Reject)
            Check(test.Source, test.Imports, true);
        Console.WriteLine(L.Reject.Length);

        return 0;
    }
}
