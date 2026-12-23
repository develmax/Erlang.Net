namespace Erlang.Analysis;

public sealed record Function(string Module, string Name, int Arity)
{
    public string Label => $"{Name}/{Arity}";
}
