namespace Erlang;

// Identity adapter only. Actual process headers/Host carriers own backing.
internal sealed class RePattern(RuntimeRegexEngine411 owner, ReCode code)
{
    internal RuntimeRegexEngine411 Owner { get; } = owner;
    internal ReCode Code { get; } = code;
    internal ReMagicBacking Backing597 => Code.Backing597;
}
