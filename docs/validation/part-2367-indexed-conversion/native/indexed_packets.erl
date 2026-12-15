-module(indexed_packets).
-export([run/2]).
-define(I(X), is_integer(X), X >= -128, X < 128).
run(Id,L) -> collect(Id,L,2,[]).
collect(Id,[],_,L) -> send(Id,lists:reverse(L),3);
collect(Id,[{K,V}|T],I,A) when is_integer(K) ->
    if ?I(K), is_binary(V) ->
            collect(Id,T,I+2,[<<9,K:8,V/binary>>|A]);
       ?I(K) ->
            try erlang:iolist_to_binary(V) of
                B -> collect(Id,T,I+2,[<<9,K:8,B/binary>>|A])
            catch error:Why -> {failed,Why} end;
       true -> {failed,{I,bounds}}
    end;
collect(_,_,_,_) -> invalid.
send(_,[],_) -> done;
send(Id,[H|T],I) ->
    case submit(Id,H) of
        {sent,_} -> send(Id,T,I+2);
        {failed,badarg}=E -> E;
        {failed,Why} -> {failed,{I,Why}}
    end.
submit(a,<<9,1,_/binary>>) -> {failed,badarg};
submit(a,<<9,2,_/binary>>) -> {failed,rejected};
submit(a,B) -> {sent,B};
submit(_,_) -> stopped.
