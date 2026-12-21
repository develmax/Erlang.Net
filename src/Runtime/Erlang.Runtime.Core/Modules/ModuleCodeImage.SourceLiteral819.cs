namespace Erlang;

public sealed partial class ModuleCodeImage
{
    private ModuleLiteralDomain? literalDomain819;
    private PreparedSourceLiteralView? sourceLiteralView819;
    internal ModuleLiteralDomain? LiteralDomain819 => Volatile.Read(ref literalDomain819);
    internal PreparedSourceLiteralView? SourceLiteralView819 => Volatile.Read(ref sourceLiteralView819);

    internal void BindLiteralDomain819(ModuleLiteralDomain domain)
    {
        if (Interlocked.CompareExchange(ref literalDomain819, domain, null) is not null)
            throw new InvalidOperationException(SourceLiteralNames.Invalid);
    }

    internal void BindSourceLiteralView819(PreparedSourceLiteralView view)
    {
        if (LiteralDomain819 is null || Interlocked.CompareExchange(ref sourceLiteralView819, view, null) is not null)
            throw new InvalidOperationException(SourceLiteralNames.Invalid);
    }
}
