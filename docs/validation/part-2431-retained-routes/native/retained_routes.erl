-module(retained_routes).
-record(ctx,{target,via,waiting=[]}).
-export([run/2,request/3,prepare/2,step/1,log/1]).
run(Msg,Via) -> relay(Msg,#ctx{via=Via}).
relay(Msg,C) ->
    if C#ctx.via =:= fallback ->
        case whereis(missing_receiver) of
            undefined -> C#ctx.via ! Msg;
            P -> P ! Msg
        end;
       true -> C#ctx.via ! Msg
    end.
request(P,T,F) -> save(#ctx{target=P},T,F).
save(#ctx{target=P,waiting=Q}=C,T,F) ->
    R=make_ref(),
    case erlang:is_process_alive(P) of
        true ->
            P ! {self(),ask,R},
            C#ctx{waiting=[{R,T,F}|Q]};
        false ->
            F ! {T,failed},
            C
    end.
prepare(M,S) ->
    case catch M:step(S) of
        {'EXIT',{undef,_}} -> S;
        {'EXIT',Why} ->
            retained_routes:log([{demo,fail},{M,{step,[S]}},{reason,Why}]),
            S;
        V -> V
    end.
step(fail) -> exit(broken);
step(X) -> {ok,X}.
log(X) -> self() ! X.
