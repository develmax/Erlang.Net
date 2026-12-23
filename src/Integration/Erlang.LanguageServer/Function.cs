namespace Erlang.LanguageServer;

internal record Function(string Module, string Name, int Arity)
{
    public string Label => $"{Name}/{Arity}";
}
