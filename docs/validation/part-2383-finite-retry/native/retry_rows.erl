-module(retry_rows).
-export([scan/2,class/1,step/1]).
scan([Row|Rows],Initial) ->
    case select(Row) of
        miss -> scan(Rows,Initial);
        batch ->
            case many(Row) of
                done -> done;
                Err -> scan(Rows,Err)
            end;
        single ->
            case one(Row) of
                done -> done;
                Err -> scan(Rows,Err)
            end
    end;
scan([],Initial) -> Initial.
select(Row) ->
    case ?MODULE:class(Row) of
        none -> miss;
        a -> batch;
        b -> single
    end.
many(Row) -> ?MODULE:step(Row).
one(Row) ->
    try
        {ok,Value} = ?MODULE:step(Row),
        done = ?MODULE:step(Value)
    catch _:_ -> {fail,wrong}
    end.
class({Type,_}) -> Type.
step({_,Value}) -> Value;
step(Value) -> Value.
