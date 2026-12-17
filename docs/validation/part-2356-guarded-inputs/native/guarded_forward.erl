-module(guarded_forward).
-export([send/2,choose/2,dispatch/3,join/2]).
-record(meta,{value,flag}).
send(#meta{flag=F}=M,C) when F==start;F==stop -> relay(M,C);
send(M,C) -> relay(M#meta{flag=stop},C).
relay(#meta{flag=F},C) -> route(C,F).
route(raw,start) -> io_lib:format("~p",[wrap(1)]);
route(raw,_) -> io_lib:format("~p",[wrap(2)]);
route(_,_) -> io_lib:format("~p",[wrap(3)]).
choose(#meta{flag=F}=M,C) when F==start; F==42 -> mixed(M,C);
choose(M,C) -> mixed(M#meta{flag=stop},C).
mixed(#meta{flag=F},C) -> loose(C,F).
loose(raw,start) -> io_lib:format("~p",[wrap(4)]);
loose(raw,_) -> io_lib:format("~p",[wrap(5)]);
loose(_,_) -> io_lib:format("~p",[wrap(6)]).
wrap(X) -> {status,X}.
dispatch(_,_,V) when V == []; V == <<>> -> [];
dispatch(M,L,V) -> M:join(L,V).
join(L,V) -> {L,V}.
