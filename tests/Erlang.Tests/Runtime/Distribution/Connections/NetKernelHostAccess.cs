namespace Erlang.Tests;

internal static class NetKernelHostAccess
{
    internal static byte[] Resource(string name)
    {
        using Stream source = typeof(NetKernelHostAccess).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException(NetKernelHostNames.Invariant);
        using var output = new MemoryStream();
        source.CopyTo(output);

        return output.ToArray();
    }
}
