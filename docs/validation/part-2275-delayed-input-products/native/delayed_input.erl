-module(delayed_input).
-export([prepare/1,values/1]).
prepare([]) ->
    ok = probe:init(),
    probe:write([{atom_to_binary(K,utf8), K} || K <- [node()|nodes()]]),
    {ok,probe:done()}.
values(L) ->
    [{atom_to_binary(K,utf8), K} || K <- L].
