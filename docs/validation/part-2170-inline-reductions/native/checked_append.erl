-module(checked_append).
-export([pack/1]).
pack(Items) ->
    try fill(<<>>,Items) of
        Output when is_bitstring(Output) -> {done,Output}
    catch
        throw:skip -> {saved,Items}
    end.
fill(B,[{chunk,V,S,U,K}|T]) ->
    Val = read(V),
    Size = read(S),
    Unit = read(U),
    Kind = read(K),
    if is_integer(Val), Unit =:= 1, Kind =:= byte -> ok;
       true -> throw(skip)
    end,
    if 0 =< Size, Size =< 8, T =:= [] -> <<B/binary,Val:Size>>;
       Size =:= 8 -> fill(<<B/binary,Val:8>>,T);
       true -> throw(skip)
    end;
fill(B,[]) -> B.
read({value,X}) -> X;
read(explode) -> error(broken);
read(_) -> throw(skip).
