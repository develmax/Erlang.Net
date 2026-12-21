using System.Security.Cryptography;
using System.Text.Json;
namespace Erlang.Tests;

internal static class DebugInternalAccess
{
    internal static void Require(bool value)
    {
        if (!value) throw new InvalidOperationException(DebugInternalTestNames.Failure);
    }

    internal static byte[] Beam()
    {
        byte[] Read(string name)
        {
            using var input = typeof(DebugInternalAccess).Assembly.GetManifestResourceStream(DebugInternalTestNames.Prefix + name)!;
            using var output = new MemoryStream();
            input.CopyTo(output);

            return output.ToArray();
        }
        var hashes = JsonSerializer.Deserialize<Dictionary<string, string>>(Read(DebugInternalTestNames.Manifest))!;
        byte[] bytes = Read(DebugInternalTestNames.Beam);
        Require(hashes.Count == 1 && hashes[DebugInternalTestNames.Beam] == Convert.ToHexString(SHA256.HashData(bytes)));

        return bytes;
    }

    internal static ErlangFunction Capture(ProcessRuntime runtime, string function, int arity)
    {
        object?[] args = [runtime, DebugInternalTestNames.Module, function, arity, null];
        Require((bool)typeof(ProcessRuntime).Assembly.GetType(DebugInternalTestNames.Native, true)!.GetMethod(DebugInternalTestNames.Capture, DebugInternalTestNames.Members)!.Invoke(null, args)!);

        return (ErlangFunction)args[4]!;
    }

    internal static async Task Initialize(ProcessRuntime runtime)
    {
        await global::Erlang.Tests.PreparedBeamFixtureScope.RunAsync(
            runtime,
            (registry, scope) =>
        {
            Require(!registry.HasExport(DebugInternalTestNames.Module, DebugInternalTestNames.Get, 1));
            var image = scope.Prepare(() => registry.PrepareBeam(Beam(), new BeamDependencySelection([DebugInternalTestNames.Runtime])));
            Require(image.NativePrimitiveExports.Count == 2 && image.NativePrimitiveExports.Contains(new BeamFunctionSignature(DebugInternalTestNames.Get, 1)) && image.NativePrimitiveExports.Contains(new BeamFunctionSignature(DebugInternalTestNames.Set, 2)));

            return ValueTask.FromResult<Action<ModuleRegistry>>(_ =>
            {
                Require(registry.PublishPreparedBeam(image).Status == BeamPublicationStatus.Published);
                var exports = registry.Exports.Where(e => e.Module == DebugInternalTestNames.Module).ToArray();
                Require(exports.Length == 4);
                foreach (var e in exports) Require(ReferenceEquals(registry.SourceOwner(e.Module, e.Function, e.Arity), image));
            });
        }
        );
    }

    internal static ValueTask<Term> Get(ProcessContext context, Term key) => context.Runtime.Modules.Call(
        context,
        DebugInternalTestNames.Module,
        DebugInternalTestNames.Get,
        key
    );

    internal static ValueTask<Term> Set(ProcessContext context, Term key, Term value) => context.Runtime.Modules.Call(
        context,
        DebugInternalTestNames.Module,
        DebugInternalTestNames.Set,
        key,
        value
    );

    internal static ValueTask<Term> Enabled(ProcessContext context, bool value) => Set(context, Term.A(DebugInternalTestNames.Available), Term.A(value ? ErlangBooleanAtoms.True : ErlangBooleanAtoms.False));

    internal static async Task Error(ProcessContext context, Term query, string reason)
    {
        bool found = false;
        try
        {
            await Get(context, query);
        }
        catch (ErlangException error)
        {
            found = error.ExceptionClass == ErlangExceptionClasses.Error && error.Reason.Equals(Term.A(reason)) && error.StackTraceTerm is Cons { Head: TupleTerm { Items.Count: 4 } frame } && frame.Items[0].Equals(Term.A(DebugInternalTestNames.Module)) && frame.Items[1].Equals(Term.A(DebugInternalTestNames.Get)) && frame.Items[2].Equals(Term.List(query));
        }
        Require(found);
    }
}
