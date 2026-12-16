-module(record_updates).
-export([run/1,set/3,convert/1]).
-record(item,{mark=[],id,rest}).
-record(container,{name,child,other}).
run(#item{mark=[],id=K}=R) when is_atom(K) ->
    case lookup(K) of
        skip -> R;
        {put,V} when is_atom(V) -> R#item{mark=V}
    end;
run(Other) -> Other.
set(#container{child=#item{id=Rows}=Inner}=Outer, Values, F) ->
    Join = fun (A,B) -> F(A,B) end,
    Outer#container{child=Inner#item{id=lists:zipwith(Join,Rows,Values)}}.
convert(#item{mark=[],id=K}=R) when is_atom(K) ->
    case lookup(K) of
        skip -> R;
        {put,V} -> R#item{mark=V}
    end;
convert(Other) -> Other.
lookup(K) -> erlang:get(K).
