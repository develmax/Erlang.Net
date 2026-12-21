using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Erlang.Tests;

internal static class CodeServerOriginalFixture
{
    internal static byte[] Resource(string name)
    {
        byte[] Read(string file)
        {
            using var input = typeof(CodeServerOriginalFixture).Assembly.GetManifestResourceStream(CodeServerOriginalNames.Prefix + file)!;
            using var output = new MemoryStream();
            input.CopyTo(output);

            return output.ToArray();
        }
        var hashes = JsonSerializer.Deserialize<Dictionary<string, string>>(Read(CodeServerOriginalNames.Manifest))!;
        byte[] bytes = Read(name);
        Require(hashes[name] == Convert.ToHexString(SHA256.HashData(bytes)));

        return bytes;
    }

    internal static void Require(bool value)
    {
        if (!value) throw new InvalidOperationException(CodeServerOriginalNames.Missing);
    }

    internal static Term Text(string value) => Cons.From(value.Select(c => (Term)Term.I(c)));

    internal static BitString[] Create(string output)
    {
        string fixtureRoot = System.IO.Path.Combine(output, CodeServerOriginalNames.FixtureRoot);
        Directory.CreateDirectory(fixtureRoot);
        string[] workers = [CodeServerOriginalNames.Subject, CodeServerOriginalNames.Observer];
        foreach (string worker in workers)
            File.WriteAllBytes(System.IO.Path.Combine(output, worker + CodeServerOriginalNames.Beam), Resource(worker + CodeServerOriginalNames.Beam));

        Term A(string value) => Term.A(value);
        Term script = Term.Tuple(
            A(CodeServerOriginalNames.Script),
            Term.Tuple(Text(CodeServerOriginalNames.BootBase), Text(CodeServerOriginalNames.Version)),
            Cons.From([
                Term.Tuple(A(CodeServerOriginalNames.PreLoaded), Nil.Value),
                Term.Tuple(A(CodeServerOriginalNames.Path), Cons.From([Text(output)])),
                Term.Tuple(A(CodeServerOriginalNames.PrimLoad), Cons.From(workers.Select(A))),
                Term.Tuple(A(CodeServerOriginalNames.LoadCompleted)),
                Term.Tuple(
                    A(CodeServerOriginalNames.Apply),
                    Term.Tuple(A(CodeServerOriginalNames.Loader),
                    A(CodeServerOriginalNames.SetPath), Cons.From([Nil.Value]))
                ),
                Term.Tuple(
                    A(CodeServerOriginalNames.Kernel),
                    A(CodeServerOriginalNames.Owner),
                    Term.Tuple(A(CodeServerOriginalNames.Subject), A(CodeServerOriginalNames.StartLink), Cons.From([Text(fixtureRoot)]))
                ),
                Term.Tuple(A(CodeServerOriginalNames.Progress), A(CodeServerOriginalNames.Started))
            ])
        );
        string bootBase = System.IO.Path.Combine(output, CodeServerOriginalNames.BootBase);
        File.WriteAllBytes(bootBase + CodeServerOriginalNames.BootExtension, ExternalTermFormat.Encode(script));
        string[] arguments = [CodeServerOriginalNames.RootOption, fixtureRoot,
            CodeServerOriginalNames.BindirOption, output, CodeServerOriginalNames.BootOption, bootBase,
            CodeServerOriginalNames.ModeOption, CodeServerOriginalNames.Embedded];

        return arguments.Select(value => new BitString(Encoding.UTF8.GetBytes(value))).ToArray();
    }
}
