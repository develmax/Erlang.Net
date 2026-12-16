-module(beam_guarded_frame_joins).
-export([guarded/1, read_index/1, read_tagged/1, read_pair/1, protected/2, retained/2]).
guarded(Nr) ->
    Normal = erlang:system_info(schedulers),
    Cpu = Normal + erlang:system_info(dirty_cpu_schedulers),
    case Nr of
        _ when Nr =< Normal -> normal;
        _ when Nr =< Cpu -> cpu;
        _ -> io
    end.
read_index(Dir) ->
    case file:open(Dir ++ "/index", [raw, read]) of
        {ok, Fd} ->
            Result = case catch file:read(Fd, 1) of
                {ok, [Index]} -> {ok, Index};
                _ -> error
            end,
            ok = file:close(Fd),
            Result;
        _ -> error
    end.
read_tagged(Dir) ->
    case file:open(Dir ++ "/tagged", [raw, read]) of
        {ok, Fd} ->
            Result = case catch file:read(Fd, 1) of
                {ok, [Index]} -> {tagged, Index, Index};
                _ -> missing
            end,
            ok = file:close(Fd),
            Result;
        _ -> unavailable
    end.
read_pair(Dir) ->
    case file:open(Dir ++ "/pair", [raw, read]) of
        {ok, Fd} ->
            Result = case catch file:read(Fd, 2) of
                {ok, [A,B]} -> {pair,A,B};
                _ -> short
            end,
            ok = file:close(Fd),
            Result;
        _ -> unavailable
    end.
protected(Mode, Value) when is_atom(Mode) ->
    try need(Value) of
        N when is_integer(N) -> {ok, N};
        Other -> {other, Other}
    catch
        error:Reason -> {caught, Reason}
    end;
protected(_, Value) -> {plain, Value}.
retained(Old, Value) ->
    try need(Value) of
        Result -> {ok, Result}
    catch
        error:Reason -> {Old, Reason}
    end.
need(fail) -> erlang:error(failed);
need(Value) -> Value.
