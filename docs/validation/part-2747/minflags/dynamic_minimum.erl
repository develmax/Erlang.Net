-module(dynamic_minimum).
-export([worker/1]).

worker(Parent) ->
    Parent ! ready,
    loop(Parent).

loop(Parent) ->
    receive
        stop -> ok;
        Command ->
            Reply = case Command of
                {change, Key, Value} ->
                    try erlang:process_flag(Key, Value) of
                        Previous -> {ok, Previous}
                    catch error:Reason -> {error, Reason}
                    end;
                {retain, Binary} ->
                    put(payload, {tag, Binary}),
                    ok;
                retain_local ->
                    put(payload, {tag, binary:copy(<<37>>,4096)}),
                    ok;
                inspect ->
                    {tag, Binary} = get(payload),
                    byte_size(Binary);
                release ->
                    erase(payload),
                    ok;
                major -> erlang:garbage_collect();
                minor -> erlang:garbage_collect(self(), [{type, minor}])
            end,
            Parent ! {reply, Reply},
            loop(Parent)
    end.
