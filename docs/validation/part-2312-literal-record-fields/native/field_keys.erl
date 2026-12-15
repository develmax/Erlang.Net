-module(field_keys).
-record(option,{id,mode=off,data}).
-record(packet,{key,body}).
-export([make/1,find/1,decode/1,variable/1]).
make(absent) -> absent;
make(X) when is_binary(X) -> #option{id={1,2,3},data=X}.
find(missing) -> absent;
find([]) -> absent;
find([#option{id={1,2,3},data=V}|_]) -> V;
find([_|T]) -> find(T).
decode(#packet{key={4,5,6},body=B}) ->
    {yes,lists:duplicate(2,B)};
decode(#packet{key=K}) -> {no,{unknown,K}}.
variable(#packet{key={N,N,6}}) -> N;
variable(_) -> missing.
