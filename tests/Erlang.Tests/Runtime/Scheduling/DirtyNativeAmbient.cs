namespace Erlang.Tests;

internal static class DirtyNativeAmbient
{
    internal static readonly AsyncLocal<object?> Value = new();
}
