%% Independent suspension controls. The original hibernate_SUITE:in_place/1
%% invokes a running Common Test controller through ct:sleep/1.
-module(in_place_probe).
-export([run/1, check/1, tail/0, direct/2, dynamic/3]).

run(queued) ->
    self() ! queued_first,
    self() ! queued_last,
    ok = erlang:hibernate(),
    receive queued_first -> ok after 1000 -> error(first_lost) end,
    receive queued_last -> ok after 1000 -> error(last_lost) end,
    queued;
run(Shape) ->
    Parent = self(),
    Token = make_ref(),
    Outer = case Shape of
        deep -> fun(F) -> descend(512, F) end;
        data -> fun(F) -> with_data(0, F) end;
        both -> fun(F) -> with_data(512, F) end;
        _ -> fun(F) -> F() end
    end,
    Ref = fun() ->
              Parent ! {ready, Token, self()},
              receive {wake, Token} -> ok end
          end,
    Sleep = fun() ->
                case Shape of
                    tail ->
                        Parent ! {ready, Token, self()},
                        ok = tail();
                    last ->
                        ok = direct(Parent, Token);
                    dynamic ->
                        ok = dynamic(Parent, Token, hibernate);
                    _ ->
                        Parent ! {ready, Token, self()},
                        ok = erlang:hibernate()
                end,
                Parent ! {awoken, Token, self()},
                receive {wake, Token} -> ok end
            end,
    {First, FMon} = spawn_opt(fun() -> Outer(Ref) end, [link, monitor]),
    receive {ready, Token, First} -> ok after 4000 -> error(reference_ready) end,
    Before = await_wait(First, 1000),
    First ! {wake, Token},
    receive {'DOWN', FMon, process, First, normal} -> ok after 4000 -> error(reference_down) end,
    {Pid, Mon} = spawn_opt(fun() -> Outer(Sleep) end, [link, monitor]),
    receive {ready, Token, Pid} -> ok after 4000 -> error(sleeper_ready) end,
    WhileSleeping = await_wait(Pid, 1000),
    true = garbage_collect(Pid),
    Again = await_wait(Pid, 1000),
    receive {awoken, Token, Pid} -> error(early_wake) after 20 -> ok end,
    Pid ! {wake, Token},
    receive {awoken, Token, Pid} -> ok after 4000 -> error(missing_wake) end,
    receive {'DOWN', Mon, process, Pid, normal} -> ok after 4000 -> error(sleeper_down) end,
    {Shape, Before, WhileSleeping, Again}.

check(queued) -> ok;
check({Shape, {_,_,_,Reference}, Sleeping, Sleeping}) ->
    {_,_,Size,Size} = Sleeping,
    Max = case Shape of
        minimal -> 16;
        deep -> 1100;
        data -> 2100;
        both -> 3100;
        _ -> 16
    end,
    true = Size < Max,
    true = Size =< Reference,
    ok.

await_wait(_, 0) -> error(timeout_waiting);
await_wait(Pid, N) ->
    Keys = [status, message_queue_len, current_function, stack_size, heap_size, total_heap_size],
    case process_info(Pid, Keys) of
        [{status,waiting},{message_queue_len,0},{current_function,F},{stack_size,S},
         {heap_size,H},{total_heap_size,T}] ->
            {F,S,H,T};
        _ ->
            receive after 1 -> await_wait(Pid, N-1) end
    end.

descend(0, F) -> F();
descend(N, F) -> descend(N-1, F), ok.

with_data(Depth, F) ->
    Data = lists:seq(1, 1024),
    descend(Depth, F),
    Data = lists:seq(1, 1024),
    lists:foreach(fun(_) -> ok end, Data).

tail() -> erlang:hibernate().

direct(Parent, Token) ->
    Parent ! {ready, Token, self()},
    erlang:hibernate().

dynamic(Parent, Token, Function) ->
    Parent ! {ready, Token, self()},
    apply(erlang, Function, []).
