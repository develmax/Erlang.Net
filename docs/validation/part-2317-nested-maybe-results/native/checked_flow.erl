-module(checked_flow).
-export([run/5,prepare/2,send/7]).
-record(packet,{payload,kind,signature,unused}).
-record(data,{unused,code,stamp,pad,extra}).
-record(kind,{id,extra}).
run(#packet{payload=P,kind=K,signature=S},Choices,Nonce,Issuer,F) ->
    #data{code=Code,stamp=Stamp}=P,
    maybe
        ok ?= fresh(Stamp),
        ok ?= verify(
                checked_flow:prepare(payload,P),
                K#kind.id,S,Choices,Code,Issuer,F),
        finish(P,Nonce)
    else
        {error,Reason} -> {error,Reason}
    end.
fresh(positive) -> ok;
fresh(_) -> {error,stale}.
verify(A,B,C,D,E,F,G) ->
    case checked_flow:send(A,B,C,D,E,F,G) of
        true -> ok;
        _ -> {error,rejected}
    end.
send(A,B,C,D,E,F,G) -> self() ! {A,B,C,D,E,F,G}, G.
prepare(payload,P) -> self() ! prepared, P.
finish(P,Nonce) -> {P,Nonce}.
