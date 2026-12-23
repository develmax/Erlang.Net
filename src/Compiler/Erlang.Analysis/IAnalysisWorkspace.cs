namespace Erlang.Analysis;

internal interface IAnalysisWorkspace
{
    bool Batch { get; }

    IEnumerable<AnalysisModule> Sources();

    IEnumerable<AnalysisModule> Modules(string name);

    PersistentLookupTable ReferencesFor(AnalysisModule source);
}
