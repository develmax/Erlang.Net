namespace Erlang;

internal sealed class ProcessTraceActions : IMatchSpecTraceActions
{
    public bool Supports(string name, int arity) => arity == 1 && name is MatchSpecNames.Message or MatchSpecOperations.ControlWordSet
        || arity == 0 && name is MatchSpecNames.ReturnTrace or MatchSpecNames.ExceptionTrace or MatchSpecOperations.ControlWordGet;

    public Term Execute(ProcessContext context, string name, IReadOnlyList<Term> arguments)
    {
        if (!Supports(name, arguments.Count))
            throw MatchSpecNames.UnsupportedAction(name, arguments.Count);

        return name switch
        {
            MatchSpecOperations.ControlWordGet => context.Runtime.ReadTraceControlWord(),
            MatchSpecOperations.ControlWordSet => context.Runtime.ExchangeTraceControlWord(arguments[0]),
            _ => CoreModules.Boolean(true)
        };
    }
}
