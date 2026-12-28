using Erlang.Compiler.Passes;
using N = DirectOtpNames;
using D = DirectOtpDiagnostics;
using F = DirectOtpFixtures;

internal static class DirectOtpRejectChecks
{
    internal static int Run(string root, DirectOtpPlan plan)
    {
        int count = 0;

        void Reject(string label, Action test)
        {
            try
            {
                test();
            }
            catch (InvalidDataException)
            {
                count++;

                return;
            }

            throw new InvalidOperationException(D.Rejected + label);
        }

        var item = plan.Modules.First();
        Reject(item.Source, () => new DirectOtpSource(item with { Sha256 = F.Digest }).Read(root));
        Reject(item.Image, () => new DirectOtpSource(item with { ImageSha256 = F.Digest }).Read(root));
        Reject(F.Escape, () => DirectOtpPlan.Read(root, F.Escape, F.Digest));
        Reject(F.Empty, () => new DirectOtpSource(item with { Exports = [F.Empty] }).Read(root));
        var header = plan.Modules.First(input => input.Headers.Length > 0);
        var changed = header.Headers[0] with { Sha256 = F.Digest };
        Reject(changed.Request, () => DirectOtpPlan.Read(root, changed.Source, changed.Sha256));

        foreach (string test in F.Reject)
        {
            var parsed = BeamPassCompiler.AnalyzeSource(
                Path.Combine(root, F.Module + N.ErlangExtension),
                F.Source + test + "\n",
                (_, _, _) => null
            );
            if (parsed.Lint is not object[] { Length: 2 } lint || lint[0] is not N.Success)
                throw new InvalidDataException(D.Lint + test);
            var probe = new DirectOtpSource(item with { Module = F.Module, Exports = [F.Export] });
            object forms = Pass_erl_internal.Run_add_predefined_functions_1(parsed.Forms);
            Reject(test, () =>
            {
                probe.ReadForms(forms);
                new DirectOtpEmitter().Emit(probe);
            });
        }

        Console.WriteLine(count);

        return 0;
    }
}
