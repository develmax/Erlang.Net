-module(bound_selection).
-export([take/2]).
take(Needle,wait) ->
    ready=receive Needle -> ready after 15 -> empty end;
take(_,_) -> bypass.
