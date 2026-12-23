namespace Erlang.Analysis;

internal static class AnalysisDiagnostics
{
    internal static (string Code, string Message) BinarySegment(object source)
        => ("bad-segment", $"Incompatible binary segment value {source}.");

    internal static (string Code, string Message) UnreachableExpression()
        => ("unreachable-expression", "The preceding expression cannot return normally.");

    internal static (string Code, string Message) CoveredClause()
        => ("unreachable-clause", "Earlier conditions cover all remaining values.");

    internal static (string Code, string Message) UnreachablePattern(object input)
        => ("unreachable-clause", $"Pattern cannot match {input}.");

    internal static (string Code, string Message) UnreachableBranch()
        => ("unreachable-clause", "Condition cannot match this branch.");

    internal static (string Code, string Message) ImpossibleGuard()
        => ("impossible-guard", "Guard cannot succeed for these bindings.");

    internal static (string Code, string Message) CallbackArgument(object callable, IEnumerable<AnalysisModule.Shape> args)
        => ("callback-argument", $"Cannot invoke {callable} with ({string.Join(", ", args.AsEnumerable())}).");

    internal static (string Code, string Message) BifArgument(object label, object argument)
        => ("impossible-call", $"erlang:{label} cannot accept {argument}.");

    internal static (string Code, string Message) MissingElement(int arity, object n)
        => ("impossible-call", $"Tuple of arity {arity} has no element {n}.");

    internal static (string Code, string Message) ContradictoryGuards()
        => ("impossible-guard", "Contradictory guards exclude this clause.");

    internal static (string Code, string Message) ReturnType(object label, object result, IEnumerable<AnalysisModule.TypeSignature> contracts)
        => ("return-type", $"{label} returns {result}, expected {string.Join(" | ", contracts.Select(s => s.Result))}.");

    internal static (string Code, string Message) Budget(object label)
        => ("analysis", $"Analysis budget exhausted for {label}.");

    internal static (string Code, string Message) ContractDomain(object label)
        => ("contract-domain", $"No clause of {label} accepts the declared arguments.");

    internal static (string Code, string Message) NumericOperands(object left, object right)
        => ("bad-arithmetic", $"Numeric expression cannot accept {left} and {right}.");

    internal static (string Code, string Message) ArgumentType(object module, object label)
        => ("argument-type", $"Arguments do not match any spec for {module}:{label}.");

    internal static (string Code, string Message) CallDomain(object module, object label, IEnumerable<AnalysisModule.Shape> args)
        => ("impossible-call", $"No clause of {module}:{label} accepts ({string.Join(", ", args.AsEnumerable())}).");

    internal static (string Code, string Message) CallbackPair(object name, object result)
        => ("callback-result", $"lists:{name}/3 callback must return a pair, got {result}.");

    internal static (string Code, string Message) ListArgument(object name, int arity, object list)
        => ("argument-type", $"lists:{name}/{arity} expects a list, got {list}.");

    internal static (string Code, string Message) CallbackResult(object name, object required, object result)
        => ("callback-result", $"lists:{name}/2 callback must return {required}, got {result}.");

    internal static (string Code, string Message) Record(object name, object value)
        => ("bad-record", $"Expected #{name}{{}}, got {value}.");

    internal static (string Code, string Message) UpdateKey(object field)
        => ("missing-key", $"Map has no key {field} for exact update.");

    internal static (string Code, string Message) MissingKey(object key)
        => ("missing-key", $"Map has no key {key}.");

    internal static (string Code, string Message) CallbackType(object label, object module)
        => ("callback-type", $"Spec for {label} conflicts with {module} callback.");

    internal static (string Code, string Message) Operands(object op, object lhs, object rhs)
        => ("bad-arithmetic", $"Operator {op} cannot accept {lhs} and {rhs}.");

    internal static (string Code, string Message) ZeroDivisor(object op)
        => ("bad-arithmetic", $"Operator {op} has a zero divisor.");

    internal static (string Code, string Message) MapUpdate(object initial)
        => ("impossible-match", $"Cannot update non-map {initial}.");

    internal static (string Code, string Message) Match(object shape)
        => ("impossible-match", $"Pattern cannot match {shape}.");

    internal static (string Code, string Message) Bitstring(object called)
        => ("bad-segment", $"{called}/1 requires a bitstring.");
}
