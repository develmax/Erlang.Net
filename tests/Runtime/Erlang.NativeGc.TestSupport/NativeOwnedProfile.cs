namespace Erlang.NifNativeBackend;

internal static class NativeOwnedProfile
{
    internal static bool Requested(string[] arguments)
    {
        if (arguments.Length == 4)
            return false;
        if (arguments.Length != 5 || arguments[4] != NativeOwnedProfileNames.Mode)
            throw new InvalidOperationException(NativeOwnedProfileNames.InvalidArguments);

        return true;
    }

    internal static ProcessRuntime Create(bool enabled)
        => new(new ProcessRuntimeOptions { OwnedTermsPilot506 = enabled });
}
