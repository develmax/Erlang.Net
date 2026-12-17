-module(join_paths).
-export([render/3,begin_path/5]).
-record(ctx,{owner,target,used}).
render(S,N,Env) ->
    {A,B}=split(S),
    Key=lists:append(A,N),
    {First,Second}=split(Key),
    U=proplists:get_value(Key,Env),
    Text=if B =:= [] -> "<code>" ++ A ++ "</code>"; true -> B end,
    Flag=case proplists:is_defined(Key,Env) of true -> "*"; false -> "" end,
    lists:flatten(io_lib:format("~p ~p ~p ~p ~p",[First,Second,U,Flag,Text])).
split(S) -> lists:split(1,S).
begin_path(Key,Arg,N,D,Env) ->
    S=#ctx{owner=self(),target=Env,used=sets:new()},
    walk({Key,Arg},N,D,S,[]).
walk({K,V},N,D,S,A) -> choose(K,V,N,D,S,A);
walk(X,_,_,_,A) -> X ++ A.
choose(K,V,N,D,S,A) ->
    Used=S#ctx.used,
    case sets:is_element(K,Used) of
        true -> fail(N,{"seen",[K]});
        false ->
            X=lists:reverse(walk(V,N,D,S,[])),
            D1=dict:store(extra,X,D),
            S1=S#ctx{used=sets:add_element(K,Used)},
            case dict:find(K,D) of
                {ok,F} ->
                    Y=if is_function(F) -> F(X,N,S1#ctx.target); is_list(F) -> F end,
                    walk(Y,N,D1,S1,A);
                error ->
                    warn(N,S1#ctx.owner,"unknown",[K]),
                    "?"
            end
    end.
fail(N,R) -> throw({N,R}).
warn(N,Pid,Msg,Args) -> Pid ! {N,Msg,Args}.
