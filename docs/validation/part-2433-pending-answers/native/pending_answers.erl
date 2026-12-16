-module(pending_answers).
-record(ctx,{items,pad}).
-export([run/2]).
run(M,Q) -> dispatch(M,#ctx{items=Q}).
dispatch({ask,T,F},S) -> request(S,T,F);
dispatch({done,T,F},S) ->
    catch finish(closed,S),
    F ! {T,ack},
    exit(ended);
dispatch({answer,K,A,B},#ctx{items=Old}=S) ->
    {value,{_,T,F},Rest} = lists:keytake(K,1,Old),
    F ! {T,{A,B}},
    S#ctx{items=Rest};
dispatch(_,S) -> S.
request(S,T,F) -> {T,F,S}.
finish(Why,_) -> exit(Why).
