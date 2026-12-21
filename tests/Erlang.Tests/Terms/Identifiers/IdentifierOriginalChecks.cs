using Erlang;
using System.Security.Cryptography;
using System.Text.Json;

namespace Erlang.Tests;

internal static class IdentifierOriginalChecks
{
    internal static Task PidWhole() => Compare(IdentifierOriginalNames.Pid);

    internal static Task PortWhole() => Compare(IdentifierOriginalNames.Port);

    internal static Task ReferenceWhole() => Compare(IdentifierOriginalNames.Reference);

    internal static Task FunctionPidWhole() => Compare(IdentifierOriginalNames.FunctionPid);

    internal static Task NestedFunctionReferenceWhole() => Compare(IdentifierOriginalNames.NestedFunctionReference);

    private static async Task Compare(string kind)
    {
        string output = Path.Combine(IdentifierOriginalNames.ArtifactRoot, kind, Guid.NewGuid().ToString(IdentifierOriginalNames.GuidFormat));
        Directory.CreateDirectory(output);
        var failures = new List<Exception>();
        var rows = new List<object>();
        int strict = 0;
        foreach (string requested in IdentifierOriginalNames.Requests)
        {
            string name = IdentifierOriginalNames.Prefix + kind + "-" + requested;
            try
            {
                var suite = new LibraryDependencyOriginalSuite(
                    name,
                    IdentifierOriginalNames.Module,
                    [IdentifierOriginalNames.Module],
                    [IdentifierOriginalNames.NetKernel],
                    1,
                    3
                );
                await using ProcessRuntime runtime = await LibraryDependencyOriginalHostChecks.StartRetainedSuite(suite);
                await using var actor = new RuntimeNodeFoundationHostActor(runtime);
                Term actual = await actor.InvokeAsync(async context => requested == IdentifierOriginalNames.Value
                    ? await runtime.Modules.Call(
                        context,
                        suite.Observer,
                        IdentifierOriginalNames.Run,
                        Term.A(kind)
                    )
                    : await runtime.Modules.Call(
                        context,
                        suite.Observer,
                        IdentifierOriginalNames.Profile,
                        Term.A(kind),
                        requested == IdentifierOriginalNames.Default ? Term.A(requested) : Term.I(int.Parse(requested,
                            System.Globalization.CultureInfo.InvariantCulture))
                    ))
                    .WaitAsync(IdentifierOriginalNames.Deadline);
                byte[] encoded = ExternalTermFormat.Encode(actual);
                File.WriteAllBytes(Path.Combine(output, name + IdentifierOriginalNames.ActualExtension), encoded);
                // Decode expected bytes outside runtime admission: golden DTOs must not add owner roots before the guest.
                byte[] original = LibraryDependencyOriginalHostChecks.ReadRetainedResource(name + IdentifierOriginalNames.Extension);
                Term expected = ExternalTermFormat.Decode(original);
                bool typed = expected.Equals(actual);
                bool raw = original.AsSpan().SequenceEqual(encoded);
                rows.Add(new
                {
                    Case = kind,
                    Requested = requested,
                    TypedWhole = typed,
                    RawWhole = raw,
                    OriginalSha256 = Convert.ToHexString(SHA256.HashData(original)),
                    ActualSha256 = Convert.ToHexString(SHA256.HashData(encoded)),
                    ProjectedFields = false
                });
                if (!typed || !raw)
                    throw new InvalidOperationException(IdentifierOriginalNames.Failure);
                strict++;
            }
            catch (Exception error)
            {
                failures.Add(error);
                rows.Add(new { Case = kind, Requested = requested, Error = error.ToString() });
            }
        }
        File.WriteAllText(
            Path.Combine(output, IdentifierOriginalNames.Receipt),
            JsonSerializer.Serialize(new
            {
                Case = kind,
                Examined = IdentifierOriginalNames.ExpectedPerKind,
                StrictRawTypedWhole = strict,
                Failed = failures.Count,
                Rows = rows,
                FullApiCompatibilityClaim = false
            })
        );
        if (failures.Count != 0)
            throw new AggregateException(failures);
        if (strict != IdentifierOriginalNames.ExpectedPerKind)
            throw new InvalidOperationException(IdentifierOriginalNames.Failure);
    }
}
