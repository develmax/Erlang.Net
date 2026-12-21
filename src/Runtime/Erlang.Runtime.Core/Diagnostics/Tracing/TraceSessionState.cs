namespace Erlang;

internal sealed class TraceSessionState(
    Atom name,
    long id,
    ProcessTracing tracing,
    Term tracer
)
{
    internal Atom Name { get; } = name;
    internal long Id { get; } = id;
    internal ProcessTracing Tracing { get; } = tracing;
    internal Term Tracer { get; } = tracer;
    internal LinkedListNode<TraceSessionState>? Link { get; set; }
    internal bool Alive { get; set; } = true;
    internal WeakReference<TraceSessionHandle>? Handle { get; set; }
    internal Term WeakTerm => Term.Tuple(Name, Term.I(Id));
}
