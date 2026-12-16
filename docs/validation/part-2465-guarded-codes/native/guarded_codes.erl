-module(guarded_codes).
-export([run/1,parse/1,open/1,short/1]).
run(Key) ->
    case Key of
        red -> 1;
        blue -> 2;
        green -> 3;
        I when is_integer(I), I >= 0, I =< 255 -> I
    end.
parse(Bytes) ->
    case Bytes of
        <<9,K:8,Rest/binary>> ->
            case Rest of
                <<>> -> decode(K);
                _ -> error(trailing)
            end;
        _ -> error(invalid)
    end.
decode(K) ->
    case K of
        1 -> red;
        2 -> blue;
        3 -> green;
        K when is_integer(K), K >= 0, K =< 255 -> K;
        _ -> throw(invalid)
    end.
open(K) ->
    case K of
        1 -> red;
        2 -> blue;
        3 -> green;
        K when is_integer(K), K >= 0, K =< 255 -> K;
        _ -> throw(invalid)
    end.
short(<<I:12>>) -> limited(I).
limited(K) ->
    case K of
        1 -> red;
        2 -> blue;
        3 -> green;
        K when is_integer(K), K >= 0, K =< 255 -> K;
        _ -> throw(invalid)
    end.
