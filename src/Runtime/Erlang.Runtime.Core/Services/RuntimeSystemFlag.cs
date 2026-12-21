namespace Erlang;

internal static class RuntimeSystemFlag
{
    internal static bool TrySet(Term selector, out Term result)
    {
        // The release OTP bif.c branch deliberately ignores the second argument.
        if (selector is Atom { Name: RuntimeSystemFlagNames.DebugFlags })
        {
            result = Term.A(ErlangBooleanAtoms.True);

            return true;
        }

        result = Nil.Value;

        return false;
    }
}
