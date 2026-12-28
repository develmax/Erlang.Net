namespace Erlang;

internal sealed class BeamFunctionScope : IDisposable
{
    private readonly ProcessContext context;
    private readonly IDisposable function;
    private IDisposable? location;
    private IDisposable? continuation;
    private Term? currentLocation;
    private readonly BeamOwnedRoots? ownedRoots;
    private BeamSourceLocationCache? locationCache;
    private ProcessTermFrame? locationRoots;
    private Dictionary<Term, int>? locationSlots;

    internal BeamFunctionScope(ProcessContext context, BeamLinkedFunction target, IReadOnlyList<Term> arguments)
    {
        this.context = context;
        Arguments = Array.AsReadOnly(arguments.ToArray());
        if (context.OwnedExecutionEnabled683)
            ownedRoots = new(context, 2);
        try
        {
            if (ownedRoots is not null)
            {
                locationCache = context.AcquireBeamSourceLocations154();
                locationRoots = locationCache.Frame154;
                locationSlots = locationCache.Slots154;
            }
            ownedRoots?.Prepare(0, BeamRegisterSlot.FromTerm(Term.Tuple(arguments.ToArray())), false);
            ownedRoots?.Commit(0);
            function = context.EnterBeamFunction(target.Module, target.Name, target.Arity);
        }
        catch (Exception original)
        {
            Exception? locationFailure = TryDispose(locationCache);
            Exception? argumentFailure = TryDispose(ownedRoots);
            if (locationFailure is not null || argumentFailure is not null)
                throw AggregateFailures(
                    original,
                    locationFailure,
                    argumentFailure,
                    null,
                    null,
                    null
                );
            throw;
        }
    }

    internal IReadOnlyList<Term>? Arguments { get; private set; }

    internal void SetContinuation(BeamLinkedCode code, int instructionIndex)
    {
        // A non-tail call has committed the clause. A later function_clause
        // belongs to the callee or to an explicit error in the body. Keep
        // the caller's actual live values in X and Y, not its entry snapshot.
        if (ownedRoots is not null && Arguments is not null)
        {
            Arguments = null;
            ownedRoots.Clear(0);
        }
        ClearContinuation();
        continuation = context.EnterBeamContinuation(code.ContinuationIdentities.GetOrAdd(instructionIndex, _ => new object()));
    }

    internal void ClearContinuation()
    {
        continuation?.Dispose();
        continuation = null;
    }

    // The instruction stream can point straight at a proven, immutable
    // decoder entry. Sample it as code metadata until a trace is captured.
    internal void SetInstructionLocation(Term value)
    {
        if (ReferenceEquals(currentLocation, value))
            return;
        if (ownedRoots is null || BeamLineRecipe.Find(value) is null)
        {
            SetLocation(value);

            return;
        }
        ResetLocation();
        location = context.EnterSourceLocation(value);
        currentLocation = value;
        deferredLocation = true;
    }

    private bool deferredLocation;

    private void ResetLocation()
    {
        location?.Dispose();
        location = null;
        currentLocation = null;
        deferredLocation = false;
    }

    internal void SetLocation(Term value)
    {
        if (!deferredLocation && ReferenceEquals(currentLocation, value))
            return;
        ResetLocation();
        if (ownedRoots is null)
        {
            location = context.EnterSourceLocation(value);
            currentLocation = value;

            return;
        }
        // Every shared entry has a real registered frame root, owned until the
        // final active function scope releases this exact context cache.
        BeamSourceLocationCache cache = locationCache!;
        if (!ReferenceEquals(locationRoots, cache.Frame154) || !ReferenceEquals(locationSlots, cache.Slots154))
            throw new InvalidOperationException();
        Term owned = cache.Get154(value);
        location = context.EnterSourceLocation(owned);
        currentLocation = value;
    }

    public void Dispose()
    {
        Arguments = Array.Empty<Term>();
        IDisposable? previousContinuation = continuation;
        continuation = null;
        Exception? continuationFailure = TryDispose(previousContinuation);
        IDisposable? previousLocation = location;
        location = null;
        Exception? locationFailure = TryDispose(previousLocation);
        Exception? functionFailure = TryDispose(function);
        BeamSourceLocationCache? previousCache = locationCache;
        locationCache = null;
        locationRoots = null;
        locationSlots = null;
        currentLocation = null;
        Exception? frameFailure = TryDispose(previousCache);
        Exception? argumentFailure = TryDispose(ownedRoots);
        if (continuationFailure is not null || locationFailure is not null || functionFailure is not null
            || frameFailure is not null || argumentFailure is not null)
            throw AggregateFailures(
                null,
                continuationFailure,
                locationFailure,
                functionFailure,
                frameFailure,
                argumentFailure
            );
    }

    // Static helpers allocate no closure/container before every cleanup attempt.
    private static Exception? TryDispose(IDisposable? value)
    {
        try
        {
            value?.Dispose();

            return null;
        }
        catch (Exception failure)
        {
            return failure;
        }
    }

    // Only called AFTER all cleanup attempts; allocation failure cannot skip one.
    private static AggregateException AggregateFailures(
        Exception? original,
        Exception? first,
        Exception? second,
        Exception? third,
        Exception? fourth,
        Exception? fifth
    )
    {
        var failures = new List<Exception>();
        if (original is not null) failures.Add(original);
        if (first is not null) failures.Add(first);
        if (second is not null) failures.Add(second);
        if (third is not null) failures.Add(third);
        if (fourth is not null) failures.Add(fourth);
        if (fifth is not null) failures.Add(fifth);

        return new AggregateException(failures);
    }
}
