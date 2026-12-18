using Erlang.Compiler.Passes;
using static Erlang.Compiler.Passes.PassPrimitives;

namespace Erlang.Compiler;

/// <summary>
/// Compile a virtual source tree with the OTP ASN.1 passes. Keys in the
/// result are file names relative to the requested output directory.
/// The caller owns the subsequent Erlang compilation.
/// </summary>
public static class Asn1Compiler
{
    public static IReadOnlyDictionary<string, byte[]> Generate(
        string sourcePath,
        IReadOnlyDictionary<string, string> sources,
        IReadOnlyList<Term> options
    )
        => Generate(
            sourcePath,
            sources,
            options,
            null,
            null
        );

    /// <summary>Pass binary ETS inputs and comparable modification times for virtual files.
    /// A non-null database map also requests the generated ASN.1 databases.</summary>
    public static IReadOnlyDictionary<string, byte[]> Generate(
        string sourcePath,
        IReadOnlyDictionary<string, string> sources,
        IReadOnlyList<Term> options,
        IReadOnlyDictionary<string, byte[]>? databases,
        IReadOnlyDictionary<string, DateTime>? modificationTimes
    )
    {
        ArgumentException.ThrowIfNullOrEmpty(sourcePath);
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(options);

        return BeamPassCompiler.OnWorkerAsync(() =>
        {
            using var services = new Asn1Services(sources, databases, modificationTimes);
            Current!.Asn1 = services;
            try
            {
                object result = Pass_asn1ct.Run_compile_2(Text(sourcePath), From(options.Select(ToValue)));
                if (result is not "ok")
                {
                    throw new InvalidDataException(PassDiagnostics.AsnFailed(Show(result)));
                }
            }
            catch (Asn1Services.ErlangCompilationRequested)
            {
                // asn1ct has completed all generation and asked c:c/2 to
                // compile the result. Preserve the actual options in info/0.
            }
            catch (Fault error)
            {
                throw new InvalidDataException(PassDiagnostics.AsnFailed(Show(error.Reason)), error);
            }
            finally
            {
                JoinChildren(Current);
            }

            return services.OutputFiles();
        }).GetAwaiter().GetResult();
    }
}
