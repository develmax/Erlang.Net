-module(proven_tails).
-export([run/1,combine/1,mixed/2,public/2,escaped/0]).
run(B) ->
    case B of
        <<1,T/binary>> -> forward(T,[a]);
        <<2,T/binary>> -> forward(T,[b,c])
    end.
forward(B,L) when is_binary(B),is_list(L) -> pack(B,L,[]).
pack(B,L,A) -> {B,L,A}.
combine(X) ->
    V=make(X),
    rev(V,[]).
make([]) -> [];
make([H|T]) -> [H] ++ make(T).
rev(L,T) when is_list(L) -> lists:reverse(L,T).
mixed(B,L) -> uncertain(B,L).
uncertain(B,L) when is_binary(B),is_list(L) -> pack(B,L,[]).
public(B,L) when is_binary(B),is_list(L) -> pack(B,L,[]).
escaped() -> fun private/2.
private(B,L) when is_binary(B),is_list(L) -> pack(B,L,[]).
