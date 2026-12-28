using System.Security.Cryptography;
using System.Text;
using Erlang.Compiler;
using Erlang.Differential;

namespace Erlang.Tests;

public static partial class SourceLoadNifHostChecks
{
    private static async Task StaticAndComputedTargets()
    {
        static byte[] ReadResource(string suffix)
        {
            var assembly = typeof(SourceLoadNifHostChecks).Assembly;
            string name = assembly.GetManifestResourceNames().Single(item => item.EndsWith(suffix, StringComparison.Ordinal));
            using Stream stream = assembly.GetManifestResourceStream(name)!;
            using var bytes = new MemoryStream();
            stream.CopyTo(bytes);

            return bytes.ToArray();
        }

        string source = Encoding.UTF8.GetString(ReadResource(LoadNifApplyNames.Source));
        byte[] image = ReadResource(LoadNifApplyNames.Image);
        Require(Convert.ToHexString(SHA256.HashData(image)) == LoadNifApplyNames.Digest);
        using var generated = GeneratedModuleCompiler.Compile(source);
        foreach (var definition in new ModuleDefinition?[] { new Parser(source).ParseModule(), generated.Definition, null })
        {
            await using var runtime = new ProcessRuntime();
            if (definition is null)
            {
                var prepared = runtime.Modules.PrepareBeam(image, new BeamDependencySelection([LoadNifApplyNames.Module]));
                Require(runtime.Modules.PublishPreparedBeam(prepared).Status == BeamPublicationStatus.Published);
            }
            else
            {
                definition.Register(runtime.Modules);
            }

            await CheckApplyTargets(runtime);
        }
    }

    private static async Task CheckApplyTargets(ProcessRuntime runtime)
    {
        var module = Term.A(SourceLoadNifHostNames.Erlang);
        var function = Term.A(SourceLoadNifHostNames.Function);
        var path = Term.I(SourceLoadNifHostNames.Value);
        var info = Term.I(SourceLoadNifHostNames.Marker);
        var expected = Term.Tuple(
            Term.A(SourceLoadNifHostNames.Error),
            Term.Tuple(Term.A(SourceLoadNifHostNames.BadLibrary), Term.String(SourceLoadNifHostNames.ApplyRejectedMessage))
        );
        var owner = runtime.Modules.CurrentCodeImage(LoadNifApplyNames.Module)!;
        int calls = 0;
        Install(
            runtime.Modules,
            (context, capability, arguments) =>
            {
                var caller = Consume(capability, context);
                Require(ReferenceEquals(caller.Image, owner));
                Require(arguments.SequenceEqual(new Term[] { path, info }));
                Refused(capability, context);
                calls++;

                return ValueTask.FromResult<Term>(path);
            }
        );

        await NifAdmissionHostBridge.Context(
            runtime,
            async context =>
            {
                ValueTask<Term> Invoke(string route, params Term[] arguments) => runtime.Modules.Call(
                    context,
                    LoadNifApplyNames.Module,
                    route,
                    arguments
                );

                // OTP 29.2.1 emits call_ext_only erlang:load_nif/2 for all four forms.
                string[] direct = [
                    SourceLoadNifHostNames.Direct,
                    LoadNifApplyNames.Constant,
                    LoadNifApplyNames.LiteralFun,
                    LoadNifApplyNames.ApplyFun
                ];
                foreach (string route in direct)
                {
                    int before = calls;
                    Require(path.Equals(await Invoke(route, path, info)));
                    Require(calls == before + 1 && References(context, owner) == 0);
                }

                Term[] computed = [module, function, path, info];
                Require(expected.Equals(await Invoke(LoadNifApplyNames.Computed, computed)));
                var wrapped = Term.Tuple(Term.A(LoadNifApplyNames.Wrapped), expected);
                Require(wrapped.Equals(await Invoke(LoadNifApplyNames.NonTail, computed)));
                Require(expected.Equals(await Invoke(LoadNifApplyNames.Variadic, Term.List(path, info))));
                Require(expected.Equals(await Invoke(LoadNifApplyNames.Indirect, path, info)));
                Require(calls == direct.Length && References(context, owner) == 0);
            }
        );
    }
}
