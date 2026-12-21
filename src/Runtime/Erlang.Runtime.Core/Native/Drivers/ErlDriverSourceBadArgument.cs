namespace Erlang;

internal sealed class ErlDriverSourceBadArgument : Exception
{
    internal ErlDriverSourceBadArgument() : base(ErlangErrorReasons.BadArgument)
    {
    }
}
