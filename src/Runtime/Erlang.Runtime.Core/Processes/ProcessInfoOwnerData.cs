namespace Erlang;

internal readonly record struct ProcessInfoOwnerData(Term Binary, Term Magic, Term Backtrace);
