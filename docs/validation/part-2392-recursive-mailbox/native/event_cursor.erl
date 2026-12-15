-module(event_cursor).
-export([run/1]).
-record(config,{enabled,ticket}).
-record(tasks,{pending=[],delayed=[],done=false}).
run(true) -> start(true);
run(false) -> start(false).
start(B) ->
    R=make_ref(),
    C=#config{enabled=B,ticket=R},
    T=#tasks{},
    put(ticket,R),
    self() ! {reply,{R,request},get(answer)},
    loop(C,step(C,T,1,end_of_data),T,[]).
loop(#config{enabled=true}=C,{0,end_of_data},#tasks{pending=[],delayed=[],done=D},A) ->
    result(C,A,D);
loop(#config{enabled=false}=C,{0,end_of_data},_Unused,A) ->
    result(C,A,finished);
loop(#config{ticket=R}=C,{N,I}=Cursor,T,A) ->
    receive
        {reply,{R,_Unused},false} ->
            loop(C,step(C,T,N-1,I),T,A);
        {reply,{R,Who},true} ->
            case C#config.enabled of
                false -> result(C,A,rejected);
                true ->
                    U=mark(Who,T),
                    loop(C,step(C,U,N-1,I),U,A)
            end;
        {event,Key,update,_,_} ->
            U=drop(Key,T),
            loop(C,step(C,U,N,I),U,A);
        M when element(1,M) == push; element(1,M) == save; element(1,M) == retain ->
            loop(C,Cursor,T,[M|A]);
        {set,K,X,Y} ->
            change(K,X,Y),
            loop(C,Cursor,T,A);
        _Other ->
            loop(C,Cursor,T,A)
    end.
step(C,T,N,I) -> put(step,{C,T}), {N,I}.
result(C,A,V) -> put(last,C),{A,V}.
mark(K,T) -> put(mark,K), T#tasks{done=true}.
drop(K,T) -> put(drop,K), T#tasks{pending=[]}.
change(K,X,Y) -> put(K,{X,Y}).
