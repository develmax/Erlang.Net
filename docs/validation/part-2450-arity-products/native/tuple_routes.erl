-module(tuple_routes).
-export([run/2]).
-record(report,{time,info}).
run(_K, E) when is_record(E,report) -> pass;
run(K,T) ->
    Stamp=erlang:now(),
    case T of
        {entry,Id,A,B} -> emit(K,T,Stamp,Stamp,Id,A,[B]);
        {entry,Id,A,B,C} -> emit(K,T,Stamp,Stamp,Id,A,[B,C]);
        {timed,Id,A,B,S} -> emit(K,T,Stamp,S,Id,A,[B]);
        {timed,Id,A,B,C,S} -> emit(K,T,Stamp,S,Id,A,[B,C]);
        {brief,X,Y} -> summary(T,Stamp,Stamp,X,Y);
        {brief,X,Y,S} -> summary(T,Stamp,S,X,Y);
        {skipped,N} ->
            Level=4,
            {ok,#report{time=Stamp,info=[{level,Level},{skipped,N}]}};
        _ -> erlang:put(missing,[failed,T]), false
    end.
emit(K,T,A,B,I,X,Y) -> {K,T,A,B,I,X,Y}.
summary(T,A,B,X,Y) -> {T,A,B,X,Y}.
