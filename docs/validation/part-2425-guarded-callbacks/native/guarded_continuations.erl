-module(guarded_continuations).
-export([run/2,paths/1,guarded/1]).
run(K,V) when K==b; K==d; K==z -> V;
run(c,L) when is_list(L) -> lists:map(fun guarded/1,L);
run(K,V) when K==a; K==y -> [V];
run(_,L) when is_list(L) -> L;
run(K,V) -> throw({{oops},{{invalid,{K,V}}}}).
guarded(X) ->
  try read(X)
  catch error:{badkey,_}=T -> throw({{bad},{T}})
  end.
paths(Vs) when is_list(Vs) ->
  lists:flatmap(fun({x,_}) -> []; ({_,L}) -> L end,Vs);
paths(X) when is_tuple(X) ->
  [_A,_B|Rest]=tuple_to_list(X),
  lists:append(Rest).
read(X) -> maps:get(key,X).
