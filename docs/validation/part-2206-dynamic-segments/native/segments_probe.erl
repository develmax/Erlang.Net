-module(segments_probe).
-export([pack/3,clock/3,fmt/3,loose/2,reduce/1]).
pack(send,empty,_) -> <<0:24>>;
pack(read,<<W:8,B/binary>>,_) when 1 == W, 3 == byte_size(B); 2 == W, 6 == byte_size(B) ->
    list_to_tuple([X || <<X:W/unit:8>> <= B]);
pack(read,<<W:8,B/binary>>,_) when 2 < W, W < 255 -> {W,B};
pack(read,B,_) -> error({width,B});
pack(send,{W,B},_) when 0 < W, W < 255 -> <<W:8,B/binary>>;
pack(send,T,_) ->
    L=tuple_to_list(lists:last(T)),
    W=length(L) div 3,
    B= << <<X:W/unit:8>> || X <- L >>,
    <<W:8,B/binary>>.
loose(L,W) -> << <<X:W/unit:8>> || X <- L >>.
clock(read,<<V:16>>,_) ->
    K=base(1 == V bsr 15),
    calendar:gregorian_seconds_to_datetime(V + K);
clock(read,B,_) -> error({invalid,B});
clock(send,{{_A},{_B}}=D,_) when {{0},{0}} =< D, D < {{8},{9}} ->
    S=segments_probe:reduce(D),
    V=S-base(S < 400),
    0=V bsr 16,
    <<V:16>>;
clock(send,empty,_) -> <<0:16>>.
reduce({{X},{Y}}) -> X*100+Y.
base(true) -> 100;
base(false) -> 400.
fmt(read,B,C) when is_binary(B) -> check(B,C);
fmt(read,B,_) -> error({invalid,B});
fmt(send,empty,_) -> <<>>;
fmt(send,{line,A,B,I,T},_) when (A == a orelse A == b),is_integer(I),0 =< I,
    (T == r orelse T == s),(T /= s orelse A /= b) ->
    iolist_to_binary([atom_to_list(A),":",B,integer_to_list(I),atom_to_list(T)]);
fmt(send,D,C) ->
    B=iolist_to_binary(D),
    {line,_,_,_,_}=check(B,C),
    B.
check(B,C) -> {line,a,B,C,r}.
