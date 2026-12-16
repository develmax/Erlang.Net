-module(sized_updates).
-record(packet,{length,kind,flag}).
-export([set/4,override/2]).
set(P,K,B,[]) ->
    case B of
        [] -> R=P#packet{length="e"}, override(R,K);
        <<>> -> R=P#packet{length="b"}, override(R,K);
        {F,_} when is_function(F,2) -> R=P#packet{kind=K}, clear(R);
        _ -> P#packet{length=bytes(B),kind=K}
    end;
set(_,_,_,Value) -> Value.
bytes(B) when is_binary(B) -> integer_to_list(byte_size(B));
bytes(L) when is_list(L) -> integer_to_list(iolist_size(L)).
override(P,[]) -> P;
override(P,K) -> P#packet{kind=K}.
clear(P=#packet{flag=keep}) -> P;
clear(P) -> P#packet{length=undefined}.
