-module(tagged_transfer_probe).
-export([run/3,decide/3,relay/3,dispatch/4,open/3,external/3,choose/3]).
-record(cfg,{id,mode}).
run(C,T,B) ->
    case decide(C,T,B) of
        {ready,X} -> relay(C,false,X);
        {failed,R} -> {failed,R}
    end.
decide(_,true,B) -> {ready,B};
decide(_,_,B) -> {failed,B}.
relay(#cfg{mode=extra}=C,Flag,B) -> dispatch(C,send,B,[Flag]);
relay(#cfg{mode=true}=C,true,B) -> dispatch(C,retry,B,[]);
relay(C,_,B) -> dispatch(C,send,B,[]).
dispatch(C,T,B,L) -> {C,T,B,L}.
open(C,T,B) ->
    case choose(C,T,B) of
        {ready,X} -> relay(C,false,X);
        {failed,R} -> {failed,R}
    end.
choose(_,true,B) -> {ready,B};
choose(_,false,B) -> {failed,B};
choose(_,_,B) -> {other,B}.
external(C,T,B) -> open(C,T,B).
