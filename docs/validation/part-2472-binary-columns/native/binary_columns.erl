-module(binary_columns).
-export([run/1,open/1]).
run(B) when is_binary(B) ->
    try decode(B) catch throw:R -> {rejected,R} end.
decode(B) ->
    case B of
        <<4:8,T/binary>> ->
            case fields(T,keep) of
                [A,B2|Rest] ->
                    Extra = note(Rest),
                    {row,left,A,note(B2),Extra,done};
                [_A|_B] -> throw(short);
                _ -> throw(empty)
            end;
        <<7:8,N:16,T/binary>> -> {trailing,N,T};
        <<9:8,N:16>> -> {exact,N};
        <<13:8,K:8,T/binary>> ->
            case fields(T,keep) of
                [A] ->
                    C = note(K),
                    {single,C,A,done};
                _ -> throw(wrong_size)
            end;
        <<21:8,T/binary>> ->
            L = fields(T,keep),
            Items = note(L),
            {all,Items};
        _ -> throw(invalid)
    end.
fields(B,keep) -> binary_to_list(B).
note(X) ->
    put(seen,[X|get(seen)]),
    {noted,X}.
open(B) ->
    case B of
        <<1:8,N:8>> -> {exact,N};
        <<3:8,N:8,T/binary>> -> {trailing,N,T};
        _ -> throw(invalid)
    end.
