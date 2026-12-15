-module(variant_calls).
-export([run/3]).
-record(work,{options,extra}).
-record(ctx,{name,closed,extra}).
run(P,{submit,Data},S) ->
    Ref = make_ref(),
    Next = case proplists:get_value(flag,Data#work.options) of
        true -> yes(Data,P,Ref,S);
        false -> no(Data,P,Ref,S)
    end,
    reply(P,{id,Ref}),
    finish(Next);
run(P,close,S) ->
    reply(P,{ok,closed}),
    try unregister(S#ctx.name)
    catch error:badarg -> ok
    end,
    finish(S#ctx{closed=true});
run(P,{watch,A,_},S) ->
    Next = on(A,S),
    reply(P,ok),
    finish(Next);
run(P,{clear,A},S) ->
    Next = off(A,S),
    reply(P,ok),
    finish(Next);
run(P,Unknown,S) ->
    reply(P,{error,{bad,Unknown}}),
    finish(S).
yes(A,B,C,D) -> {yes,A,B,C,D}.
no(A,B,C,D) -> {no,A,B,C,D}.
on(A,S) -> {A,S}.
off(A,S) -> {S,A}.
reply(P,V) -> P ! V.
finish(S) -> S.
