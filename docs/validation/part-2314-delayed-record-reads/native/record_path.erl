-module(record_path).
-record(r,{data,value}).
-record(s,{a,b}).
-export([route/3,run/4,find/1,inspect/1,parts/1,test/4,items/1,pick/2]).
route(Full=#r{value=V},A,B) ->
    case record_path:inspect(V) of
        yes -> next(Full,V,A,B);
        _ -> denied
    end.
next(R,V,A,B) -> {R,V,B,A}.
run(X,Y,Z,#r{value=V}) ->
    {P,_}=record_path:parts(Z),
    case record_path:test(
           X,P,Y,
           convert(V)) of
        true -> good;
        false -> {error,invalid}
    end.
convert(X) -> erlang:term_to_binary(X).
find(R) ->
    S=R#r.value,
    Values=S#s.b,
    Items=record_path:items(Values),
    case record_path:pick({k,1},Items) of
        absent -> false;
        #r{value=L} -> lists:member({m,2},L)
    end.
inspect(V) -> V.
parts(V) -> V.
test(ok,P,P,_) -> true;
test(ok,_,_,_) -> false;
test(_,_,_,_) -> other.
items(V) -> V.
pick(_,V) -> V.
