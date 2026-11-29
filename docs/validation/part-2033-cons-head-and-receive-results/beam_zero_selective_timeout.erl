-module(beam_zero_selective_timeout).
-export([poll/1, positive/1, dynamic/2, pause/1]).

poll(Key) ->
    receive
        {packet, Key, Value} -> Value
    after 0 ->
        expired
    end.

positive(Key) ->
    receive
        {packet, Key, Value} -> Value
    after 7 ->
        expired
    end.

dynamic(Key, Milliseconds) ->
    receive
        {packet, Key, Value} -> Value
    after Milliseconds ->
        expired
    end.

pause(Milliseconds) ->
    receive after Milliseconds -> discarded end,
    done.
