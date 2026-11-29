-module(beam_nested_call_decision_frames).
-export([flow/2]).
flow(Key, Mode) ->
    case probe(Key) of
        {ok, _, Value} ->
            case Mode of
                slow -> finish(Value, atom_to_list(Key));
                _ -> {quick, Value}
            end;
        _ -> missed
    end.
probe(missing) -> error;
probe(Key) -> {ok, ignored, Key}.
finish(Value, Converted) -> {Value, Converted}.
