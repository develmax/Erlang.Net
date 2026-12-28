#!/usr/bin/env escript
-mode(compile).

%% All operations run on a fresh process. The inspector consumes no entries.
main([Dir, Scenario]) ->
    "29" = erlang:system_info(otp_release),
    Info = filename:join([code:root_dir(), "releases", "29", "OTP_VERSION"]),
    {ok, VersionBin} = file:read_file(Info),
    "29.2.1" = string:trim(binary_to_list(VersionBin)),
    Parent = self(),
    Worker = fun() ->
        Calls = calls(Scenario),
        {Results, Samples} = lists:mapfoldl(fun({Name, Args}, {N, Seen}) ->
            Answer = apply(erlang, Name, Args),
            Next = case {Name, Args} of
                {get, []} ->
                    InfoSample = process_info(self(), dictionary),
                    {dictionary, Answer} = InfoSample,
                    case Scenario of
                        "observer" ->
                            Parent ! {snapshot, self(), N},
                            receive proceed -> ok after 5000 -> error(observer_timeout) end;
                        _ -> ok
                    end,
                    [{N, InfoSample} | Seen];
                _ ->
                    Seen
            end,
            {Answer, {N+1, Next}}
        end, {0, []}, Calls),
        {Count, Self} = Samples,
        Count = length(Calls),
        Parent ! {finished, self(), Calls, Results, lists:reverse(Self)}
    end,
    {Pid, Ref} = spawn_monitor(Worker),
    {Input, Expected, SelfChecks, Observed} = read(Pid, Ref, []),
    receive
        {'DOWN', Ref, process, Pid, normal} -> ok;
        {'DOWN', Ref, process, Pid, Failure} -> error({worker_failed, Failure})
    after 5000 ->
        error(exit_timeout)
    end,
    case Scenario of
        "host" ->
            1635 = length(Input),
            314 = length(SelfChecks);
        "observer" ->
            1635 = length(Input),
            314 = length(SelfChecks),
            SelfChecks = Observed;
        _ -> ok
    end,
    write(Dir, "input", Input),
    write(Dir, "expected", Expected),
    write(Dir, "self", SelfChecks),
    write(Dir, "observer", Observed),
    io:format("OTP 29.2.1 ~s schedulers ~B calls ~B self ~B observer ~B~n",
              [Scenario, erlang:system_info(schedulers_online),
               length(Input), length(SelfChecks), length(Observed)]).

read(Pid, Ref, Seen) ->
    receive
        {snapshot, Pid, N} ->
            Sample = process_info(Pid, dictionary),
            Pid ! proceed,
            read(Pid, Ref, [{N, Sample} | Seen]);
        {finished, Pid, Input, Expected, Self} ->
            {Input, Expected, Self, lists:reverse(Seen)};
        {'DOWN', Ref, process, Pid, Failure} ->
            error({worker_failed, Failure})
    after 15000 ->
        error(capture_timeout)
    end.

write(Dir, Name, Term) ->
    File = filename:join(Dir, Name ++ ".etf"),
    ok = file:write_file(File, term_to_binary(Term), [exclusive]).

calls("host") -> program();
calls("observer") -> program();
calls("collisions") ->
    %% Small values at both representable edges and boxed neighbours.
    Bound = 1 bsl 59,
    Old = [1, -5, ok, [], 1.0, {nested,[6,7]}, [23,42], <<1:3>>, Bound],
    New = [1, -5, ok, [], Bound-1, -Bound, -Bound-1, Bound, 1.0, {n,1}, [1,2]],
    vectors(Old, New);
calls("identifiers") ->
    %% These values are only used as dictionary payloads.
    Pid = list_to_pid("<0.12.0>"),
    Port = list_to_port("#Port<0.14>"),
    RemotePid = binary_to_term(<<131,88,119,7,"a@local",12:32,0:32,1:32>>),
    RemotePort = binary_to_term(<<131,89,119,7,"a@local",14:32,1:32>>),
    false = (node(RemotePid) =:= node()),
    false = (node(RemotePort) =:= node()),
    Local = [Pid,Port],
    Remote = [RemotePid,RemotePort],
    vectors([1,{nested,3}|Local++Remote], [1,{t,1}|Local++Remote]).

vectors(Old, New) ->
    [{erase, []}] ++ lists:append([
        vector(Target, Previous, Value)
        || Target <- [0,8,16], Previous <- Old, Value <- New
    ]).

vector(Target, Previous, Value) ->
    [{put,[K,case K of Target -> Previous; _ -> Value end]} || K <- [0,8,16]] ++
    [{get,[]}, {get_keys,[]}, {get_keys,[Value]},
     {garbage_collect,[]}, {put,[Target,Value]},
     {get,[]}, {get_keys,[]}, {get_keys,[Value]}, {get,[Target]},
     {garbage_collect,[]}, {get,[]}, {erase,[]}, {get,[]}].

%% Original 1,635 calls, in the original order.
program() ->
    [{erase, []}] ++ lists:append([
        [{put,[K,1]}, {put,[I,1]}] ++ snapshot() ++ [{erase, []}] ++
        [{put,[I,1]}, {put,[K,1]}] ++ snapshot() ++ [{erase, []}]
        || I <- lists:seq(0,7), K <- [8, 8 + I]
    ]) ++ lists:append([
        grow(Keys) ++ shrink(Keys) ++ [{erase, []}] ++ snapshot()
        || Keys <- [lists:seq(0,39),lists:seq(39,0,-1),[I*32 || I<-lists:seq(0,39)]]
    ]).

grow(Keys) ->
    [A,B,C|_] = Keys,
    lists:append([[{put,[K, K rem 3]}] ++ snapshot() || K <- Keys]) ++
    lists:append([[{put,[K,V]}] ++ snapshot() || K <- [A,B,C], V <- [1, 1.0, {nested,[K,42]}, 1]]) ++
    [{garbage_collect, []}] ++ snapshot().

shrink(Keys) ->
    lists:append([[{erase,[K]}] ++ snapshot() || K <- Keys]).

snapshot() ->
    [{get,[]}, {get_keys, []}, {get_keys,[1]}, {get_keys,[1.0]}].
