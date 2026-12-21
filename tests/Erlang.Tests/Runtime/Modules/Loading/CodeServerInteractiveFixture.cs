using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Erlang.Tests;

internal static class CodeServerInteractiveFixture
{
    internal static byte[] Resource(string name)
    {
        byte[] Read(string file)
        {
            using var input = typeof(CodeServerInteractiveFixture).Assembly.GetManifestResourceStream(CodeServerInteractiveNames.Prefix + file)!;
            using var output = new MemoryStream();
            input.CopyTo(output);

            return output.ToArray();
        }
        var hashes = JsonSerializer.Deserialize<Dictionary<string, string>>(Read(CodeServerInteractiveNames.Manifest))!;
        byte[] bytes = Read(name);
        Require(hashes[name] == Convert.ToHexString(SHA256.HashData(bytes)));

        return bytes;
    }

    internal static void Require(bool value)
    {
        if (!value) throw new InvalidOperationException(CodeServerInteractiveNames.Missing);
    }

    internal static Term Text(string value) => Cons.From(value.Select(c => (Term)Term.I(c)));

    internal static BitString[] Create(string output, bool app)
    {
        string fixtureRoot = System.IO.Path.Combine(output, CodeServerInteractiveNames.FixtureRoot);
        Directory.CreateDirectory(fixtureRoot);
        Directory.CreateDirectory(System.IO.Path.Combine(fixtureRoot, CodeServerInteractiveNames.Lib));
        if (app)
            Directory.CreateDirectory(System.IO.Path.Combine(
                fixtureRoot,
                CodeServerInteractiveNames.Lib,
                CodeServerInteractiveNames.AppDirectory,
                CodeServerInteractiveNames.Ebin
            ));
        string[] workers = [CodeServerInteractiveNames.Subject, CodeServerInteractiveNames.Observer];
        foreach (string worker in workers)
            File.WriteAllBytes(
                System.IO.Path.Combine(output, worker + CodeServerInteractiveNames.Beam),
                Resource(worker + CodeServerInteractiveNames.Beam)
            );

        Term A(string value) => Term.A(value);
        Term script = Term.Tuple(
            A(CodeServerInteractiveNames.Script),
            Term.Tuple(Text(CodeServerInteractiveNames.BootBase), Text(CodeServerInteractiveNames.Version)),
            Cons.From([
                Term.Tuple(A(CodeServerInteractiveNames.PreLoaded), Nil.Value),
                Term.Tuple(A(CodeServerInteractiveNames.Path), Cons.From([Text(output)])),
                Term.Tuple(A(CodeServerInteractiveNames.PrimLoad), Cons.From(workers.Select(A))),
                Term.Tuple(A(CodeServerInteractiveNames.LoadCompleted)),
                Term.Tuple(
                    A(CodeServerInteractiveNames.Apply),
                    Term.Tuple(A(CodeServerInteractiveNames.Loader),
                    A(CodeServerInteractiveNames.SetPath), Cons.From([Nil.Value]))
                ),
                Term.Tuple(
                    A(CodeServerInteractiveNames.Kernel),
                    A(CodeServerInteractiveNames.Owner),
                    Term.Tuple(A(CodeServerInteractiveNames.Subject), A(CodeServerInteractiveNames.StartLink), Cons.From([Text(fixtureRoot)]))
                ),
                Term.Tuple(A(CodeServerInteractiveNames.Progress), A(CodeServerInteractiveNames.Started))
            ])
        );
        string bootBase = System.IO.Path.Combine(output, CodeServerInteractiveNames.BootBase);
        File.WriteAllBytes(bootBase + CodeServerInteractiveNames.BootExtension, ExternalTermFormat.Encode(script));
        string[] arguments = [CodeServerInteractiveNames.RootOption, fixtureRoot,
            CodeServerInteractiveNames.BindirOption, output, CodeServerInteractiveNames.BootOption, bootBase,
            CodeServerInteractiveNames.ModeOption, CodeServerInteractiveNames.Interactive];

        return arguments.Select(value => new BitString(Encoding.UTF8.GetBytes(value))).ToArray();
    }
}
