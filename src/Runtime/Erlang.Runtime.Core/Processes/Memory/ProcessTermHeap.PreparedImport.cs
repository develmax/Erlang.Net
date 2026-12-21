namespace Erlang;

internal sealed partial class ProcessTermHeap
{
    internal PreparedHeapImport PrepareHeapImport(ProcessTermFrame caller, Term portable)
        => PrepareHeapImportWithLiteral801(caller, portable, null);

    internal PreparedHeapImport PrepareHeapImportWithLiteral801(ProcessTermFrame caller, Term portable, ModuleLiteralRoots? carriedLiteral801)
    {
        if (Monitor.IsEntered(Gate)) throw new InvalidOperationException(HeapFunctionLayout.Invalid);
        using ProcessTermBorrow borrow = BorrowWithLiteral801(caller, portable, carriedLiteral801);
        using PreparedMapGraph maps = PrepareMapGraph517(portable, false);
        using PreparedMapGraphUse admitted = maps.AdmitBuilds517();
        ProcessTermFrame staging = Enter();
        try
        {
            ProcessTermConstruction custody = staging.BeginConstruction514(portable);
            Term value = ImportPrepared(
                portable,
                maps,
                custody,
                admitted
            );

            return new PreparedHeapImport(staging, value);
        }
        catch
        {
            staging.Dispose();
            throw;
        }
    }
}
