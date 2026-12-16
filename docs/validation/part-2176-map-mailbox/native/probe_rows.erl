-module(probe_rows).
-export([add_row/1, drop_row/1, drop_raw/1, init_row/0, take_row/1, inspect_row/1, flip_row/1, fetch/1, remember/2, forward/3, check/2]).
fetch(K) -> get(K).
remember(K,V) -> put(K,V).
forward(K,Name,Tag) -> put(phase,{Name,Tag}), get(K).
check(K,X) -> put(K,X), get(confirm).

add_row(#{key:=blue}=Conf) ->
    case init_row() of ready -> {ready,Conf}; Other -> Other end.
drop_row(#{key:=blue}) -> finish(), ready.
finish() ->
    case get(running) of absent -> ready; _ -> erase(running), ready end.
drop_raw(#{key:=blue}) -> unverified(), ready.
unverified() -> get(confirm).

init_row() ->
    case ?MODULE:fetch(running) of
        absent ->
            C = #{key=>blue,args=>{blue,go,[]}},
            case ?MODULE:check(definition,C) of
                {found,X} -> ready = ?MODULE:remember(recorded,X);
                Other -> Other
            end;
        _ -> ready
    end.
take_row(Key) when is_atom(Key) ->
    case ?MODULE:fetch(running) of
        P when is_pid(P) ->
            Old = ?MODULE:forward(reply,Key,[]),
            case ?MODULE:fetch(pending) of
                [] -> _ = ?MODULE:remember(finished,yes), done;
                _ -> done
            end,
            Old;
        _ -> idle
    end.

keys() -> get(keys).
insert_row(Key,Value) -> {Key,Value}.
inspect_row({add,Value}) ->
    case lists:member(named,keys()) of
        true -> {error,present};
        _ -> insert_row(named,Value)
    end;
inspect_row(remove) ->
    case ?MODULE:fetch(running) of
        P when is_pid(P) ->
            case ?MODULE:forward(reply,x,remove) of
                {fail,Why} -> {fail,Why};
                _ -> removed
            end;
        _ -> missing
    end;
inspect_row(query) ->
    case ?MODULE:fetch(running) of
        P when is_pid(P) ->
            case ?MODULE:forward(reply,x,query) of
                {fail,_} -> missing;
                X -> X
            end;
        _ -> missing
    end.

flip_row(on) ->
    _ = case lists:member(named,keys()) of
            false ->
                case ?MODULE:fetch(shape) of
                    {ok,#{kind:=file,config:=#{mode:=read}}} -> ?MODULE:remember(edge,hit);
                    _ -> ?MODULE:remember(edge,#{callbacks=>[{reverse,fun lists:reverse/1}]})
                end;
            true -> idle
        end,
    done;
flip_row(off) ->
    _ = ?MODULE:remember(edge,idle),
    _ = case ?MODULE:fetch(shape) of
            {ok,#{kind:=file,config:=#{mode:=read}}} ->
                ?MODULE:remember(edge,{fun(_,_) -> skip end,on});
            _ -> idle
        end,
    done.