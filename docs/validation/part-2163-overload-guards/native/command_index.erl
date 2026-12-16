-module(command_index).
-export([append/3,fresh/0,bound/1,guarded/1]).
-record(wx_ref,{ref,type,state=[]}).
-define(env(),(case erlang:get(wx_env) of {wx_env,E,_,_} -> E; _ -> erlang:error({wx,unknown_env}) end)).
-define(check(T),((T) =:= item orelse (T):parent_class(item))).
append(#wx_ref{type=T}=R,N,V) when is_integer(N),is_integer(V) ->
    ?check(T), wxe_util:queue_cmd(R,N,V,?env(),65),
    wxe_util:rec(65);
append(#wx_ref{type=T}=R,N,Text) when is_integer(N),is_list(Text) orelse is_binary(Text) ->
    ?check(T), V=unicode:characters_to_binary(Text),
    wxe_util:queue_cmd(R,N,V,?env(),66),
    wxe_util:rec(66).
fresh() ->
    Op=411,
    wxe_util:queue_cmd(?env(),Op),
    wxe_util:rec(Op).
bound(E) ->
    Op=560,
    wxe_util:queue_cmd(E,?env(),Op),
    wxe_util:rec(Op).
guarded([]) -> forwarded.
