namespace Erlang.LanguageServer;

internal record Occurrence(
    Function Key,
    bool Definition,
    int Start,
    int End
);
