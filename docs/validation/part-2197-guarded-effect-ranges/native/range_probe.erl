-module(range_probe).
-export([bounds/0,input/3,print/1,record/3,enabled/2,emit/4,dynamic/2]).
bounds() ->
    Total = ?MODULE:input(a,b,4*7),
    Width = max(3*4, Total div 3),
    Count = if Width > 3*4 -> 3; Width =< 3*4 -> max(2, Total div Width) end,
    {Width,Count}.
input(_,_,_) -> get(total).
print(A) -> list({test,9},A).
list({X,Y},A) -> record(id,format,[X,Y,A]).
dynamic({X,Y},A) -> record(other,fmt,[X,Y,A]).
record(Key,Fmt,Args) ->
    case get(Key) of
        undefined ->
            case ?MODULE:enabled(test,log) of
                true -> erlang:apply(?MODULE,emit,[#{origin=>sample},event|[Fmt,Args]]);
                false -> ok
            end,
            put(Key,true),
            ok;
        true -> ok
    end.
enabled(_,_) -> get(flag).
emit(_,_,F,A) -> put(seen,{F,A}).
