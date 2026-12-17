-module(capture_fields).
-export([single/1,alias/1,combined/2,prior/2,shadow/2]).
single({cfg,A,Xs,B,C}) -> [row(A,X,C,B) || X <- Xs].
alias({cfg,A,Xs,B,C}=All) -> Out=[row(A,X,C,B) || X <- Xs], {All,Out}.
combined(P,{B,C}) -> [row(P,X,C,B) || X <- [1,2]].
prior(Seq,Map) ->
    Z=[V || #{v:=V} <- Seq],
    #{pair:={A,B}}=Map,
    [row(Z,X,A,B) || X <- Seq].
shadow({cfg,A,Xs,B,C},Key) -> [row(A,Key,C,B) || A <- Xs].
row(A,B,C,D) -> {A,B,C,D}.
