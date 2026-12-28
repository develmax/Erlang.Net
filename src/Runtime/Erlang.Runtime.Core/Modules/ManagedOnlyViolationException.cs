namespace Erlang;

/// <summary>A prohibited runtime path was reached before any code on that path was run.</summary>
public sealed class ManagedOnlyViolationException : InvalidOperationException
{
    internal ManagedOnlyViolationException(
        string operation,
        string? module = null,
        string? function = null,
        int? arity = null
    ) : base(ManagedOnlyDiagnostics.Rejected(
        operation,
        module,
        function,
        arity
    ))
    {
        Operation = operation;
        Module = module;
        Function = function;
        Arity = arity;
    }

    public string Operation { get; }
    public string? Module { get; }
    public string? Function { get; }
    public int? Arity { get; }
}
