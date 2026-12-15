-module(event_state).
-export([ask/3,notice/2,respond/2,respond/3]).
-record(ctx,{m,addr,renew,forward,old,id,data,server}).
ask(id,_,#ctx{id=P}=C) -> {reply,P,C};
ask(stop,_,C) -> {stop,normal,ok,C};
ask({again,{E,_,P,_}},_,#ctx{id=P}=C) -> {reply,wrap(E),C};
ask({again,{_,_,_,Msg}},_,#ctx{m=M,data=D}=C) ->
    note(retry,run,[]),
    {R,S}=M:respond(Msg,D),
    {reply,R,C#ctx{data=S}};
ask(Msg,_,#ctx{old=true,m=M,data=D}=C) ->
    {R,S}=M:respond(Msg,D),
    {reply,R,C#ctx{data=S}};
ask(Msg,From,#ctx{m=M,data=D}=C) ->
    case M:respond(Msg,From,D) of
        {reply,R,S} -> {reply,R,C#ctx{data=S}};
        {noreply,S} -> {noreply,C#ctx{data=S}};
        {stop,R,S} -> {stop,normal,R,C#ctx{data=S}}
    end.
notice({lost,P,R},#ctx{renew=true,id=P,addr=A}=C) ->
    note(lost,retry,[R,A]),
    case renew(C) of
        {ok,Next,S} ->
            link(Next),
            put(next,Next),
            {noreply,C#ctx{id=Next,data=S}};
        Error ->
            note(fail,reason,[Error]),
            {stop,normal,C}
    end;
notice({lost,P,R},#ctx{renew=false,id=P}=C) ->
    note(closed,reason,[R]),
    {stop,normal,C};
notice({lost,P,R},#ctx{server=P}=C) ->
    {stop,{shutdown,R},C};
notice(Msg,#ctx{forward=true,m=M,data=D}=C) ->
    case M:respond(Msg,D) of
        {noreply,S} -> {noreply,C#ctx{data=S}};
        {stop,S} -> {stop,normal,C#ctx{data=S}}
    end;
notice(_,#ctx{}=C) -> {noreply,C}.
renew(#ctx{data=D}) -> get(D).
wrap({bad,_}=T) -> T;
wrap(E) -> {bad,E}.
note(A,B,C) -> put(log,{A,B,C}).
respond(broken,_) -> bad;
respond(M,D) -> {M,{M,D}}.
respond(stop2,F,D) -> {stop,F,D};
respond(M,F,D) -> {M,F,{M,D}}.
