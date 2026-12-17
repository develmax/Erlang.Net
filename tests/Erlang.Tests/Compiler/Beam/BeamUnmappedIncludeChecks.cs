using Erlang.Compiler;
using static Erlang.Tests.BeamDocumentationEmissionChecks;

namespace Erlang.Tests;

internal static class BeamUnmappedIncludeChecks
{
    internal const string TestName = "compiler/beam/preserve-source-argument-for-unmapped-header-search";
    private const string WrongFile = "An EPP file attribute lost the recorded directory of the source argument.";
    private const string MainFile = "recorded_probe.erl";
    private const string Outer = "inner/outer.hrl";
    private const string Inner = "values.hrl";

    internal static Task Run()
    {
        var temporary = Directory.CreateTempSubdirectory("beam-logical-includes-");
        try
        {
            string root = temporary.FullName;
            temporary.CreateSubdirectory("inner");
            string source = Path.Combine(root, MainFile);
            File.WriteAllText(
                source,
                """
                -module(recorded_probe).
                -include("inner/outer.hrl").
                -export([value/0]).
                value()->?VALUE.
                """
            );
            File.WriteAllText(Path.Combine(root, Outer), "-include(\"values.hrl\").\n");
            File.WriteAllText(Path.Combine(root, Inner), "-define(VALUE, 42).\n");

            // compile:file(Name, [binary,debug_info]) on OTP-29.1.1 preserves
            // ".." when returning to the main directory from an inner header.
            foreach (string prefix in new[] { "src/../generated/", "generated/", "" })
            {
                var profile = new BeamReleaseBuildProfile(
                    "10.0.6",
                    prefix + MainFile,
                    ".",
                    [],
                    [],
                    RecordSourceFileInLineTable: true
                );
                byte[] image = CodeGeneration.CompileBeamFile(source, buildProfile: profile);
                byte[] chunk = Chunks(image).Single(item => item.Id == "Dbgi").Data;
                Term decoded = ExternalTermFormat.Decode(RawEtf(chunk));
                if (decoded is not TupleTerm { Items: [_, _, TupleTerm { Items: [var forms, _] }] })
                {
                    throw new InvalidOperationException(WrongFile);
                }

                var files = Cons.Items(forms).OfType<TupleTerm>()
                    .Where(item => item.Items is [Atom { Name: "attribute" }, _, Atom { Name: "file" }, TupleTerm])
                    .Select(item => ((TupleTerm)item.Items[3]).Items[0]);
                string[] expected = [MainFile, Outer, Inner, Outer, MainFile];
                if (!files.SequenceEqual(expected.Select(name => Term.String(prefix + name))))
                {
                    throw new InvalidOperationException(WrongFile);
                }
            }
        }
        finally
        {
            temporary.Delete(recursive: true);
        }

        return Task.CompletedTask;
    }
}
