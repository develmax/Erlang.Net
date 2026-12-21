using System.Security.Cryptography;
using System.Text.Json;
namespace Erlang.Tests;

internal static class DebugSameHostAccess
{
    internal static void Require(bool value)
    {
        if (!value) throw new InvalidOperationException(DebugSameHostNames.Failure);
    }

    internal static byte[] Beam()
    {
        byte[] Read(string name)
        {
            using var input = typeof(DebugSameHostAccess).Assembly.GetManifestResourceStream(DebugSameHostNames.Prefix + name)!;
            using var output = new MemoryStream();
            input.CopyTo(output);

            return output.ToArray();
        }
        var hashes = JsonSerializer.Deserialize<Dictionary<string, string>>(Read(DebugSameHostNames.Manifest))!;
        byte[] bytes = Read(DebugSameHostNames.Beam);
        Require(hashes.Count == 1 && hashes[DebugSameHostNames.Beam] == Convert.ToHexString(SHA256.HashData(bytes)));

        return bytes;
    }

    internal static async Task Initialize(ProcessRuntime runtime)
    {
        await global::Erlang.Tests.PreparedBeamFixtureScope.RunAsync(
            runtime,
            (registry, scope) =>
        {
            Require(!registry.HasExport(DebugSameHostNames.Module, DebugSameHostNames.Function, 2));
            var image = scope.Prepare(() => registry.PrepareBeam(Beam(), new BeamDependencySelection([DebugSameHostNames.Runtime])));
            Require(image.NativePrimitiveExports.Count == 1 && image.NativePrimitiveExports.Contains(new BeamFunctionSignature(DebugSameHostNames.Function, 2)));

            return ValueTask.FromResult<Action<ModuleRegistry>>(_ =>
            {
                Require(registry.PublishPreparedBeam(image).Status == BeamPublicationStatus.Published);
                var exports = registry.Exports.Where(e => e.Module == DebugSameHostNames.Module).ToArray();
                Require(exports.Length == 3);
                foreach (var export in exports) Require(ReferenceEquals(registry.SourceOwner(export.Module, export.Function, export.Arity), image));
            });
        }
        );
    }

    internal static async Task Same(
        ProcessContext context,
        Term a,
        Term b,
        bool expected
    )
    {
        Term value = await context.Runtime.Modules.Call(
            context,
            DebugSameHostNames.Module,
            DebugSameHostNames.Function,
            a,
            b
        );
        Require(value.Equals(Term.A(expected ? ErlangBooleanAtoms.True : ErlangBooleanAtoms.False)));
    }

    internal static ErlangFunction Capture(ProcessRuntime runtime)
    {
        object?[] args = [runtime, DebugSameHostNames.Module, DebugSameHostNames.Function, 2, null];
        Require((bool)typeof(ProcessRuntime).Assembly.GetType(DebugSameHostNames.Native, true)!.GetMethod(DebugSameHostNames.Capture, DebugSameHostNames.Members)!.Invoke(null, args)!);

        return (ErlangFunction)args[4]!;
    }
}
