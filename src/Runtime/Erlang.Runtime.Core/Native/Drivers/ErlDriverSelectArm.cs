namespace Erlang;

internal sealed class ErlDriverSelectArm(ErlDriverSelectRow row)
{
    internal ErlDriverSelectRow Row { get; } = row;
    internal ulong Generation { get; } = row.Generation;
    internal ErlDriverPort? Reader { get; } = row.Reader;
    internal ErlDriverPort? Writer { get; } = row.Writer;
    internal ulong ReadGeneration { get; } = row.ReadGeneration;
    internal ulong WriteGeneration { get; } = row.WriteGeneration;
    internal ErlDriverSelection? Wait { get; set; }
}
