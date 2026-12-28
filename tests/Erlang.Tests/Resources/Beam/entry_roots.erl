-module(entry_roots).
-export([run/1, restricted/1, binary_tail/1, probe/2]).

run({Mode,Value}) ->
    try probe(Mode,Value) of
        V -> {ok,V}
    catch
        Class:Reason:Stack -> {Class,Reason,frames(Stack)}
    end.

frames([{?MODULE,_,_,_}=Head|T]) -> [Head|frames(T)];
frames(_) -> [].

restricted({accepted,N}) when is_integer(N), N>0 -> N.
binary_tail(<<0,0,T/binary>>) -> binary_tail(T);
binary_tail(<<1,_/binary>>) -> ok.

probe(head,V) -> restricted(V);
probe(remote,V) -> ?MODULE:restricted(V);
probe(binary,V) -> ?MODULE:binary_tail(V);
probe(after_collect,V) ->
    true=garbage_collect(),
    R=restricted(V),
    {R,V};
probe(explicit,V) ->
    put(saved,V),
    true=garbage_collect(),
    erlang:error(function_clause);
probe(explicit_args,V) ->
    true=garbage_collect(),
    erlang:error(function_clause,[V]);
probe(saved,V) ->
    true=garbage_collect(),
    {V,?MODULE:restricted({accepted,4}),V};
probe(nested,V) ->
    F=fun() -> true=garbage_collect(), {V,V} end,
    true=garbage_collect(),
    F();
probe(fail,V) ->
    true=garbage_collect(),
    throw({reason,V});
probe(alias,V) ->
    true=garbage_collect(),
    {V,V}=try probe(nested,V) catch _:Why -> Why end,
    {V,ok}.
