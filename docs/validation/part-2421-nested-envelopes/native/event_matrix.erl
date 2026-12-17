-module(event_matrix).
-export([run/2]).
-record(ctx,{active=true,key,source,action,owner}).
run({note,_,{To,change,{P,Values}}},S) when node(P)==node() ->
    Result=apply_change(P,Values,S),
    To!{changed,P},
    Result;
run({_Tag,GL,_Message},S) when node(GL)/=node() ->
    {done,S};
run({_Tag,GL,{Pid,{binding,M,Op,Name},Text}},S) ->
    Info=prepare(Pid,#ctx{key=Name,action=Op,owner=M}),
    emit(stamp(),Info,Text,GL,S),
    {done,S};
run({_Tag,GL,{Pid,Info=#ctx{},Text}},S) ->
    emit(stamp(),prepare(Pid,Info),Text,GL,S),
    {done,S};
run({fault,GL,{Pid,_,[{binding,Name}|Rest]}},S) ->
    report(stamp(),prepare(Pid,#ctx{key=Name}),Rest,GL,S),
    {done,S};
run(_Any,S) -> {done,S}.
stamp() -> self()!stamp.
prepare(Pid,Info) -> self()!prepared,{Pid,Info}.
emit(T,I,D,G,S) -> self()!{emitted,T,I,D,G,S}.
report(T,I,D,G,S) -> self()!{reported,T,I,D,G,S}.
apply_change(P,V,S) -> {changed,P,V,S}.
