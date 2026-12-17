using System.Security.Cryptography;
using System.Text;
using Erlang;
using Erlang.Compiler;

namespace Erlang.Tests;

internal static class BeamOtpImageChecks
{
    internal const string TestName = "compiler/beam/prepared-exports-defer-to-the-invoking-runtime";
    private const string Different = "A complete BEAM differs from deterministic OTP-29.1.1 output.";
    private const string IncorrectExport = "A prepared external function lost its identity or resolved before invocation.";
    private const string InvalidDecoding = "Unbound ETF decoding accepted an external function without a factory.";

    // Pinned OTP-29.1.1 compile:file(File, [binary, deterministic]).
    // This assertion is independent of the opcode and execution checks.
    internal static void Require(byte[] image, string expected)
    {
        string actual = Convert.ToHexStringLower(SHA256.HashData(image));
        if (actual != expected)
        {
            throw new InvalidOperationException($"{Different} Expected {expected}, actual {actual}.");
        }
    }

    internal static async Task Run()
    {
        static BeamModule Compile(string source) => BeamModule.PrepareWithDeferredExports(CodeGeneration.CompileBeamModule(
            Encoding.UTF8.GetString(BeamModuleEmissionChecks.Read(source)),
            source
        ));

        BeamModule imported = Compile("beam_auto_imported_fun.erl");
        BeamModule explicitModule = Compile("beam_external_fun_probe.erl");
        await using var runtime = new ProcessRuntime();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            if (await imported.Invoke(context, "capture") is not FunctionTerm
                {
                    ExternalIdentity: { Module.Name: "erlang", Function.Name: "is_integer", Arity: 1 }
                } check
                || !Term.A("true").Equals(await check.Invoke(context, [Term.I(7)]))
                || !Term.A("false").Equals(await check.Invoke(context, [Term.A("seven")]))
                || await explicitModule.Invoke(context, "converter") is not FunctionTerm
                {
                    ExternalIdentity: { Module.Name: "erlang", Function.Name: "atom_to_list", Arity: 1 }
                } converter
                || !Term.String("converted").Equals(await converter.Invoke(context, [Term.A("converted")])))
            {
                throw new InvalidOperationException(IncorrectExport);
            }

            byte[] encoded = ExternalTermFormat.Encode(converter);
            try
            {
                _ = ExternalTermFormat.Decode(encoded);
            }
            catch (ErlangException error) when (error.Reason.Equals(Term.A(ErlangErrorReasons.BadArgument)))
            {
                return Nil.Value;
            }

            throw new InvalidOperationException(InvalidDecoding);
        });
    }
}
