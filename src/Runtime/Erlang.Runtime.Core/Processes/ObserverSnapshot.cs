namespace Erlang;

public sealed record ObserverSnapshot(
    int Processes,
    long Messages,
    string LargestMailbox,
    int LargestQueue,
    int Online,
    int Busy,
    int Ready,
    int Tables,
    long Objects,
    long PayloadBytes,
    ObserverTable[] LargestTables,
    bool Partial
);
