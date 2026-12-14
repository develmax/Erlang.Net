-module(deferred_map).
-export([dispatch/1, descriptor/0, adapt/1, same/1]).
descriptor() ->
    #{rows => [#{id=>base},#{id=>live, field=>{custom,fun prepare/1}}],
      note => other, apply_to => fun dispatch/1}.
adapt(Items) ->
    case proplists:get_value(mode,Items) of
        {old,V} -> lists:keyreplace(mode,1,Items,{mode,{new,V}});
        _ -> Items
    end.
same(V) ->
    case get_pair(V) of
        {old,V} -> store(V,{matched,V});
        _ -> V
    end.
get_pair(_) -> get(test_pair).
store(A,B) -> {A,B}.
dispatch(#{brief := yes}) ->
    notice(short,[wrap(seed())]),
    finish(short);
dispatch(#{actor := Actor, level := Level, name := Name}) ->
    Value = decorate(prepare(Name),outer,[]),
    reset_seen(),
    End = case Actor of
        {_,_} -> [];
        _ -> [extra]
    end,
    {ready,Token} = launch([{actor,Actor},{item,Value},{level,Level},{current,seed()},last] ++ End),
    [{cost,N}] = inspect(Token,[cost]),
    notice(long,[wrap(Actor),N,Value]),
    receive
        {From,complete} ->
            done = stop(Token),
            From ! acknowledged
    end.
notice(Kind,Values) -> put(noticed,{Kind,Values}).
finish(Kind) -> {finished,Kind}.
seed() -> get(seed).
wrap(V) -> {wrapped,V}.
prepare(Name) -> {prepared,Name}.
decorate(V,Tag,_) -> {Tag,V}.
reset_seen() -> erase(launched).
launch(List) -> put(launched,List),get(launch_result).
inspect(Token,_) -> put(inspected,Token), get(details).
stop(Token) -> put(stopped,Token),get(stop_result).
