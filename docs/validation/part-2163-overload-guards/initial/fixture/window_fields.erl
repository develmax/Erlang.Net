-module(window_fields).
-export([measure/2,put/2]).
-record(wx_ref,{ref,type,state=[]}).
-define(env(),(case erlang:get(wx_env) of {wx_env,E,_,_} -> E; _ -> erlang:error({wx,unknown_env}) end)).
-define(check(T),((T) =:= item orelse (T):parent_class(item))).
measure(#wx_ref{type=T}=R,{A,B}=D) when is_integer(A),is_integer(B) ->
    ?check(T), wxe_util:queue_cmd(R,D,?env(),45);
measure(#wx_ref{type=T}=R,{A,B,C,D}=S) when is_integer(A),is_integer(B),is_integer(C),is_integer(D) ->
    ?check(T), wxe_util:queue_cmd(R,S,?env(),46).
put(R,{A,B,C,D}=S) when is_record(R,wx_ref),is_integer(A),is_integer(B),is_integer(C),is_integer(D) ->
    put(R,S,[]);
put(#wx_ref{type=T}=R,{A,B}=S) when is_integer(A),is_integer(B) ->
    ?check(T), wxe_util:queue_cmd(R,S,?env(),47).
put(_,_,[]) -> forwarded.
