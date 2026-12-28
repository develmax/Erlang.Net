using Erlang;
using static DirectCheckNames;
using static Erlang.Term;
using N = LanguageCheckNames;

internal sealed record LanguageWorkload(
    int Workers,
    int Calls,
    int StateReads,
    long AllocatedBytes,
    long BeforeHeapBytes,
    long AfterHeapBytes
)
{
    private static DirectProbe Stored(string key, Term value)
        => new(
            N.Terms,
            N.Load,
            [Tuple(A(N.Features), A(key))],
            Tuple(A(Value), value)
        );

    internal static async Task<LanguageWorkload> Exercise(ProcessRuntime runtime, LanguageCapture fixture)
    {
        Term Result(string function)
            => ((TupleTerm)fixture.Probes.Single(p => p.Module == N.Features && p.Function == function
                && p.Arguments.Length == 0).Expected).Items[1];

        var specs = new MapTerm(fixture.Probes.Where(p => p.Module == N.Features && p.Function == N.Info && !p.Exception)
            .Select(p => new KeyValuePair<Term, Term>(p.Arguments[0], ((TupleTerm)p.Expected).Items[1])));
        DirectProbe[] reads =
        [
            Stored(N.Configured, A(N.On)),
            Stored(N.Active, Result(N.Enabled)),
            Stored(N.SpecialWords, Result(N.SpecialWords)),
            Stored(N.Definitions, specs)
        ];
        var examples = fixture.Probes.Where(item => !item.Exception).DistinctBy(item => item.Key).ToArray();
        if (examples.Length != N.Methods)
            throw new InvalidDataException(Invalid);
        var before = GC.GetTotalMemory(false);
        var allocated = GC.GetTotalAllocatedBytes();
        var actors = Enumerable.Range(0, N.WorkerCount)
            .Select(_ => LanguageObservation.Observe(runtime, [.. examples, .. reads])).ToArray();
        var runs = await Task.WhenAll(actors);
        if (runs.Any(items => items.Length != N.Methods + reads.Length || items.Any(item => !item.Match)))
            throw new InvalidDataException(Mismatch + N.Features);

        return new(
            actors.Length,
            actors.Length * examples.Length,
            actors.Length * reads.Length,
            GC.GetTotalAllocatedBytes() - allocated,
            before,
            GC.GetTotalMemory(false)
        );
    }
}
