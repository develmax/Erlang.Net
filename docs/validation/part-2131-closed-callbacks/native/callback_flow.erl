-module(callback_flow).
-export([relay/1,wrap/1,choose/2,ask/0,send/1,action/2,action/3,unsafe/1,handler/1,strict/1,
         run/2,neg/2,finish/3]).
choose(Name,L) ->
    Rows=[{?MODULE,fun a/1},{?MODULE,fun b/1}],
    walk(Rows,Name,clean(L)).
a(one)->true;
a(two)->true;
a({other,_})->true;
a(_)->false.
b({three,_,_})->true;
b(three)->true;
b(_)->false.
clean(L) ->
    L1=pass(L,fun a/1,x),
    pass(L1,fun b/1,y).
pass(L,_,_) -> L.
walk([],N,L) -> done(N,L);
walk([{M,F}|T],N,L) ->
    case lists:any(F,L) of
        true -> {Y,Z}=lists:partition(fun(X)->F(X) end,L), M:finish(N,Z,Y);
        false -> walk(T,N,L)
    end.
done(N,L)->{none,N,L}.
finish(N,Z,Y)->{N,Z,Y}.
ask()->try ?MODULE:action(ok,{from,self()},forever) catch exit:{missing,_}->absent end.
send(V)->try ?MODULE:action(ok,{from,V}) catch exit:{missing,_}->absent end.
action(ok,{from,V},forever)->V.
action(ok,{from,fail})->exit({missing,server});
action(ok,{from,wrong})->exit({missing,server,extra});
action(ok,{from,err})->erlang:error({missing,server});
action(ok,{from,V})->V.
unsafe(V)->try ?MODULE:action(ok,{from,element(1,V)}) catch error:badarg->invalid end.
handler(V)->try ?MODULE:action(ok,{from,V}) catch exit:{missing,X}->X end.
strict(V)->try ?MODULE:action(ok,{from,V}) catch exit:{missing,other}->absent end.
run(K,L)->
    try A=flags(L,1), finish_flags(K,A)
    catch throw:invalid->Meta=[{error_info,#{cause=>invalid}}],error(badarg,[K,L],Meta);
          error:E->Args=[K,L],error(E,Args,[{error_info,#{module=>test}}])
    end.
flags([{flag,set}|T],A)->flags(T,A bor 1);
flags([{flag,clear}|T],A)->flags(T,A band (bnot 1));
flags([],A)->A;
flags(_,_)->throw(invalid).
finish_flags(fail,_)->throw(other);
finish_flags(error,_)->error(oops);
finish_flags(_,A)->A.
neg(K,V)->try ?MODULE:action(K,-V)
    catch error:E -> Args=[K,V],error(E,Args,[{error_info,#{module=>test}}]) end.
relay(L)->_= [action(ok,X) || {X,_} <- L], ok.
wrap(X)->case echo(X) of {error,{busy,P}}->{ready,P}; V->V end.
echo(X)->X.
