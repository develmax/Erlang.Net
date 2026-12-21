using System.Security.Cryptography;
using System.Text.Json;

namespace Erlang.Tests;

internal static class DebugUnalignedAccess
{
    internal static void Require(bool value)
    {
        if (!value) throw new InvalidOperationException(DebugUnalignedNames.Failure);
    }

    internal static async Task Initialize(ProcessRuntime runtime)
    {
        byte[] Read(string file)
        {
            using var input = typeof(DebugUnalignedAccess).Assembly.GetManifestResourceStream(DebugUnalignedNames.Prefix + file)!;
            using var result = new MemoryStream();
            input.CopyTo(result);

            return result.ToArray();
        }
        byte[] beam = Read(DebugUnalignedNames.Beam);
        var hashes = JsonSerializer.Deserialize<Dictionary<string, string>>(Read(DebugUnalignedNames.Manifest))!;
        Require(hashes.Count == 1 && hashes[DebugUnalignedNames.Beam] == Convert.ToHexString(SHA256.HashData(beam)));
        await global::Erlang.Tests.PreparedBeamFixtureScope.RunAsync(
            runtime,
            (registry, scope) =>
        {
            Require(!registry.HasExport(DebugUnalignedNames.Module, DebugUnalignedNames.Function, 2));
            var image = scope.Prepare(() => registry.PrepareBeam(beam, new BeamDependencySelection([DebugUnalignedNames.Runtime])));
            Require(image.NativePrimitiveExports.Count == 1 && image.NativePrimitiveExports.Contains(new BeamFunctionSignature(DebugUnalignedNames.Function, 2)));

            return ValueTask.FromResult<Action<ModuleRegistry>>(_ =>
            {
                Require(registry.PublishPreparedBeam(image).Status == BeamPublicationStatus.Published);
                var exports = registry.Exports.Where(e => e.Module == DebugUnalignedNames.Module).ToArray();
                Require(exports.Length == 3);
                foreach (var export in exports)
                    Require(ReferenceEquals(registry.SourceOwner(export.Module, export.Function, export.Arity), image));
            });
        }
        );
    }

    internal static void Representation(BitString input, BitString result, int offset)
    {
        Require(input.Equals(result) && !ReferenceEquals(input, result));
        var type = typeof(BitString);
        object backing = type.GetField(DebugUnalignedNames.Backing, DebugUnalignedNames.Members)!.GetValue(result)!;
        object source = type.GetField(DebugUnalignedNames.Backing, DebugUnalignedNames.Members)!.GetValue(input)!;
        Require(!ReferenceEquals(source, backing));
        Require((long)type.GetField(DebugUnalignedNames.Offset, DebugUnalignedNames.Members)!.GetValue(result)! == offset);
        Require((bool)backing.GetType().GetProperty(DebugUnalignedNames.Reference, DebugUnalignedNames.Members)!.GetValue(backing)!);
        byte[] buffer = (byte[])backing.GetType().GetProperty(DebugUnalignedNames.Buffer, DebugUnalignedNames.Members)!.GetValue(backing)!;
        Require(buffer.Length == Math.Max(65, (int)(((long)input.BitLength + offset + 7) / 8)));
    }

    internal static ErlangFunction Capture(ProcessRuntime runtime)
    {
        object?[] args = [runtime, DebugUnalignedNames.Module, DebugUnalignedNames.Function, 2, null];
        Require((bool)typeof(ProcessRuntime).Assembly.GetType(DebugUnalignedNames.Native, true)!
            .GetMethod(DebugUnalignedNames.Capture, DebugUnalignedNames.Members)!.Invoke(null, args)!);

        return (ErlangFunction)args[4]!;
    }
}
