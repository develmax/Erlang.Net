-module(projected_record).
-export([run/3,other/5]).
-record(item,{id,body,number,marker}).
run(A,B,L) ->
    #item{id=_}=B,
    walk(A,B,L,2,[]).
walk(A,B,[H],I,S) ->
    R=map_one(A,B,H,I,last),
    {done,lists:reverse([{I,R}|S])};
walk(A,B,[H|T],I,S) ->
    R=map_one(A,B,H,I,more),
    walk(A,B,T,I+1,[{I,R}|S]).
map_one(A,B,H,I,Flag) ->
    Res={part,[H]},
    T=B#item{body=Res,number=I,marker=Flag},
    X=convert(A,T),
    Y={wrapped,X},
    case respond(A,Y) of
        {ready,Value} -> Value;
        Error -> throw(Error)
    end.
other(A,B,H,I,Flag) ->
    Res={part,[H]},
    T=B#item{body=Res,number=I,marker=Flag},
    X=convert(A,T),
    Y={wrapped,X},
    case respond(A,Y) of
        {ready,Value} -> Value;
        Error -> throw(Error)
    end.
convert(_,X) -> X.
respond(fail,_) -> {failed,reason};
respond(_,Y) -> {ready,Y}.
