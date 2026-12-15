-module(protected_choices).
-export([ask/3,open/1,strip/2]).
ask(P,M,T) ->
    try gen_server:call(P,M,T) of
        V -> done(P,V,T)
    catch
        exit:R -> {failed,{closed,P,strip(P,R)}}
    end.
done(_,V,_) -> {done,V}.
open(Opts) ->
    try proplists:get_value(reply,Opts,none) of
        {pass,_} = X -> X;
        {fail,R} -> {fail,clean(R)}
    catch
        exit:R ->
            mark(a,b,[R]),
            {fail,{closed,R}}
    end.
strip(P,{R,{gen_server,call,_}}) -> strip(P,R);
strip(P,timeout) ->
    mark(t,delay,[P]),
    put(P,late),
    expired;
strip(_,R) -> clean(R).
clean({wrapper,V}) -> V;
clean(V) -> V.
mark(A,B,C) -> put(last,{A,B,C}).
