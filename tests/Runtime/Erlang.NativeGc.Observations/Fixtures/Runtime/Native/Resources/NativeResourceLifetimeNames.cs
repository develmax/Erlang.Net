using System.Reflection;

namespace Erlang.Tests;

internal static class NativeResourceLifetimeNames
{
    internal const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    internal const string Image = "Erlang.ModuleCodeImage";
    internal const string ImageProvider = "Erlang.NifNativeResourceImage";
    internal const string AllocationOwner = "Erlang.NifNativeAllocationOwner";
    internal const string Domain = "NativeResources524";
    internal const string TypeName = "resource524_control";
    internal const int PayloadBytes = 96;
    internal static readonly TimeSpan Deadline = TimeSpan.FromSeconds(10);
}
