-module(caught_reply).
-export([run/2,guarded/3,other/3,invoke/3,notify/4]).
-record(ctx,{id,mod,opts,ver}).
run(#ctx{mod=M,opts=O,ver=V}=C,X) ->
    case catch M:invoke(O,V,X) of
        {done,R} -> {done,R};
        {'EXIT',{undef,_}} -> {failure,missing};
        {failure,missing}=Special -> Special;
        {failure,E} -> note(C#ctx.id), {failure,{M,invoke,[O,V,X],E}};
        Else -> note(C#ctx.id), {failure,{M,invoke,[O,V,X],Else}}
    end.
guarded(#ctx{ver=V}=C,T,X) ->
    caught_reply:notify(10,check,T,[marker,C,X]),
    M=C#ctx.mod,
    O=C#ctx.opts,
    case catch M:invoke(O,V,X) of
        {done,R} when is_binary(R) -> {done,R};
        {'EXIT',{undef,_}} -> note(C#ctx.id), Why=missing, {failure,{M,invoke,[O,X],Why}};
        {failure,E} -> note(C#ctx.id), {failure,{M,invoke,[O,X],E}};
        Else -> note(C#ctx.id), {failure,{M,invoke,[O,X],Else}}
    end.
other(#ctx{ver=V}=C,T,X) ->
    Y=prepare(C,V,X),
    caught_reply:notify(10,check,T,[marker,C,Y]),
    M=C#ctx.mod,
    O=C#ctx.opts,
    case catch M:invoke(O,V,Y) of
        {done,R} when is_atom(R) -> {done,R};
        {failure,E} -> note(C#ctx.id), {failure,{M,[O,Y],E}};
        Else -> note(C#ctx.id), {failure,{M,[O,Y],Else}}
    end.
prepare(_,_,X) -> X.
invoke(_,_,X) -> X.
notify(_,_,_,_) -> ok.
note(Id) -> put(event,Id).
