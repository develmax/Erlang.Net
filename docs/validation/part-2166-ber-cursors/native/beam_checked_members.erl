-module(beam_checked_members).
-export([raw/2, filtered/2, selected/3, shared/3]).

raw(Items, Flags) ->
    S0 = unwrap(Items, Flags),
    [H|S1] = S0,
    A = {kept,H},
    [I|S2] = S1,
    B = convert(I, [2]),
    [J|S3] = S2,
    C = convert(J, [3]),
    case S3 of [] -> true; _ -> exit({trailing,S3}) end,
    Result = {row,A,B,C},
    Result.

filtered(Items, Flags) ->
    S0 = unwrap(Items, Flags),
    {Version,S1} = case S0 of
        [{5,Head}|Tail] -> {begin V = convert(Head,[]), name(V,[{named,7}]) end,Tail};
        _ -> {absent,S0}
    end,
    [I|S2] = S1,
    A = convert(I, []),
    [J|S3] = S2,
    B = convert(J, []),
    {C,S4} = case S3 of
        [K = {6,_}|Rest] -> {convert(K,[]),Rest};
        [K = {8,_}|Rest] -> {convert(K,[]),Rest};
        _ -> {absent,S3}
    end,
    {D,S5} = case S4 of
        [{9,L}|Rest2] -> {convert(L,[]),Rest2};
        _ -> {absent,S4}
    end,
    Clean = skip(S5,[]),
    case Clean of [] -> true; _ -> exit({trailing,Clean}) end,
    Result = {row,Version,A,B,C,D},
    Result.

skip([], _) -> [];
skip([{Key,_}|Tail]=All, Tags) ->
    case [X || X = Y <- Tags, Y =:= Key] of
        [] -> skip(Tail, Tags);
        _ -> All
    end.

selected(data, Value, _) ->
    Prepared = input(Value),
    begin
        Bin = bytes(Prepared, []),
        Size = byte_size(Bin),
        if 1 =< Size, Size =< 3 -> binary_to_list(Bin);
           true -> exit(invalid_size)
        end
    end;
selected(other, _, _) -> exit(invalid_key).

shared(data, Value, _) ->
    Prepared = input(Value),
    begin
        Bin = bytes(Prepared, []),
        Size = byte_size(Bin),
        if Size =:= 2 -> binary_to_list(Bin);
           true -> exit(invalid_size)
        end
    end;
shared(other, X, X) -> exit(invalid_key).

input(X) -> X.
bytes(X, _) -> list_to_binary(X).
unwrap(X, _) -> X.
name(7, _) -> named;
name(X, _) -> X.
convert(stop, _) -> exit(early);
convert(X, _) -> X.
