-module(guarded_tail_entry_argument).
-export([apply_link/2]).
apply_link(Pid, Node) when Node =:= node() -> link(Pid);
apply_link(_, _) -> ok.
