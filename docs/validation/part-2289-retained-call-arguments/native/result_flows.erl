-module(result_flows).
-export([outer/5,inner/2,combine/3,prepare/3]).
-record(ctx,{key,opts}).
outer(A,B,C,D,E) ->
    case catch {ok,work(A,B,C,D,E)} of
        {ok,V} -> lists:reverse(V);
        {'EXIT',R} -> exit(R);
        {err,L,Reason} ->
            note(L,E,Reason),
            exit(failure);
        Other -> throw(Other)
    end.
inner(S,N) ->
    case catch {ok,step(S,[],N,0)} of
        {ok,V} -> V;
        {'EXIT',R} -> exit(R);
        short -> fail(N,eof);
        Other -> throw(Other)
    end.
work(A,B,C,D,E) -> put(args,{B,C,D,E}),A().
step(S,A,N,D) -> put(state,{A,N,D}),S().
note(A,B,C) -> put(note,{A,B,C}).
fail(A,B) -> {error,A,B}.
combine(A,B,C) -> before(A,B,C) ++ " " ++ after_call(A,B,C).
before(A,B,C) -> [A,B,C].
after_call(A,B,C) -> [C,B,A].
prepare(S,C,Where) ->
    Data=dict:from_list(lists:reverse(C#ctx.opts)),
    consume(S,Data,C,Where).
consume(S,D,C,W) -> {S,D,C,W}.
