namespace Erlang;

internal sealed class RuntimeEtsFixation(Pid process, RuntimeEtsFoundationTable table)
{
    internal Pid Process { get; } = process;
    internal RuntimeEtsFoundationTable Table { get; } = table;
    internal long Count { get; set; } = 1;
    internal bool Active { get; set; } = true;
    internal LinkedListNode<RuntimeEtsFixation>? TableLink { get; set; }
    internal LinkedListNode<RuntimeEtsFixation>? ProcessLink { get; set; }
}
