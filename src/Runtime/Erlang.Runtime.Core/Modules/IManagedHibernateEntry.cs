namespace Erlang;

// A managed entry with an explicit allocation prologue can name its Live
// operand. Unannotated host delegates keep their existing portable inputs.
internal interface IManagedHibernateEntry
{
    int LiveArguments { get; }
}
