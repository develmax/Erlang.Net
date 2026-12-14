-module(transferred_products).
-export([step/3,open/2]).
-record(pair,{a,b}).
-record(cfg,{fmt}).
-record(cache,{version,stamp}).
-record(row,{pair,cfg,cache,table}).
step(arrive,_,State) -> {keep,State};
step(info,Msg,State) -> pass(Msg,step,State);
step(cast,{update,V},#row{cache=Old,table=T}=State) ->
    close(State#row{cache=Old#cache{version=next},table=T#{field=>V}},[]);
step({request,From},{replace,V},#row{table=T}=State) ->
    {next,active,State#row{table=T#{field=>V}},[{later,{request,From},repeat}]};
step(Kind,Msg,State) -> forward(step,Kind,Msg,State).
close(#row{pair=#pair{a=A,b=B},cfg=#cfg{fmt=Fmt},cache=Old,table=T}=S,Extra) ->
    Start=initial(),
    Enc=pack(Start,Fmt),
    Clock=reset(),
    {Out,Changes}=combine(Enc,Fmt,T),
    send(A,B,Out),
    New=S#row{table=Changes,cache=Old#cache{stamp=Clock}},
    forward(done,ok,New,Extra).
open(#row{pair=#pair{a=A,b=B},cfg=#cfg{fmt=Fmt},cache=Old,table=T}=S,Extra) ->
    Start=initial(),
    Enc=pack(Start,Fmt),
    Clock=reset(),
    {Out,Changes}=combine(Enc,Fmt,T),
    send(A,B,Out),
    New=S#row{table=Changes,cache=Old#cache{stamp=Clock}},
    forward(done,ok,New,Extra).
pass(Event,Action,State) -> {Event,Action,State}.
forward(Action,Kind,Event,State) -> {Action,Kind,Event,State}.
initial() -> start.
pack(X,F) -> {X,F}.
reset() -> seen.
combine(_,bad,_) -> error_result;
combine(Enc,_,Table) -> {Enc,Table}.
send(A,B,X) -> {A,B,X}.
