namespace Erlang;

internal sealed partial class ProcessTermHeap
{
    internal PreparedHeapImport PrepareHeapImport(ProcessTermFrame caller, Term portable, bool reuseExport = false)
        => PrepareHeapImportWithLiteral801(
            caller,
            portable,
            null,
            reuseExport
        );

    internal PreparedHeapImport PrepareHeapImportWithLiteral801(
        ProcessTermFrame caller,
        Term portable,
        ModuleLiteralRoots? carriedLiteral801,
        bool reuseExport = false
    )
    {
        if (Monitor.IsEntered(Gate)) throw new InvalidOperationException(HeapFunctionLayout.Invalid);
        using ProcessTermBorrow borrow = BorrowWithLiteral801(caller, portable, carriedLiteral801);
        using PreparedMapGraph maps = PreparedMapGraph.Capture(
            this,
            runtime,
            portable,
            false,
            reuseExport
        );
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
