namespace Erlang;

internal sealed record SourcePurgeOnLoad(BeamOnLoadTicket Ticket, ModuleCodeSnapshot? SavedOld);
