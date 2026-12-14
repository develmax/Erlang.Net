-module(timed_flow).
-export([stage_route/4, stage_end/2]).
-record(stage_settings,{extras=[],extend,start,first,next,clean=true}).
settings(Extend,{Start,First,Next}) ->
    #stage_settings{extend=Extend,start=Start,first=First,next=Next}.
stage_route(Left,Right,Extend,Timing) ->
    stage_inner(Left,Right,settings(Extend,Timing)).
stage_end(Key,Delay) ->
    stage_finish(Key,settings(false,{Delay,0,0})).
stage_key(_,Key) -> Key.
stage_host() -> list_to_atom("near").
stage_short(_,_) -> put(stage_branch,short).
stage_long(_,_,_) -> put(stage_branch,long).
stage_select() -> get(stage_selection).
stage_open() -> ticket.
stage_action(X,Y,Z,K) -> put(stage_action,{X,Y,Z,K}).
stage_check(_,none) -> denied;
stage_check(_,_) -> accepted.
stage_probe(_,missing) -> {failure,missing,other};
stage_probe(_,skip) -> {done,another};
stage_probe(K,_) -> {done,K}.
stage_emit(K,L) -> put(stage_args,{K,L}).
stage_cancel(K) -> put(stage_cancel,K).
stage_inner(Host,Arg,Opts) ->
    Key = stage_key(Host,Arg),
    Entries = lists:append([[{l,[Key,self()]}],Opts#stage_settings.extras,[{r,[Key,self()]}]]),
    All = if Opts#stage_settings.extend -> [{p,[node()]}|Entries]; true -> Entries end,
    Choice = stage_host(),
    _ = if Choice == Host -> stage_short(Arg,Opts); true -> stage_long(Host,Arg,Opts) end,
    Initial = Opts#stage_settings.start,
    Wait = Opts#stage_settings.first,
    More = Opts#stage_settings.next,
    Result = case stage_check(Key,Initial) of
        accepted ->
            case stage_select() of
                true -> Token = stage_open(), stage_action(Token,first,act,[Key]);
                false -> quiet
            end,
            stage_emit(Key,All),
            receive
                {begin_stage,Key} ->
                    receive {finish_stage,Key} -> {done,Key}
                    after More * 4 -> {failed,late,Key}
                    end
            after Wait * 2 -> {failed,early,Key}
            end;
        denied -> {failed,absent,Key}
    end,
    _ = case Result of
        {done,Key} -> quiet;
        {failed,Why,Key} when Why == early orelse Why == late, Opts#stage_settings.clean ->
            stage_cancel(Key);
        _ -> quiet
    end,
    Result.
stage_finish(Key,Opts) ->
    {Enabled,Token} = case stage_select() of
        true ->
            Id = stage_open(),
            stage_action(Id,second,pre,[Key]),
            {true,Id};
        false -> {false,empty}
    end,
    stage_action(Key,second,effect,[]),
    Limit = Opts#stage_settings.start,
    case stage_probe(Key,Limit) of
        {done,Key} ->
            if Enabled -> stage_action(Token,second,post,[Key]); true -> quiet end,
            {done,Key};
        Error -> Error
    end.
