-module(counted_tails).
-export([parts/2,read/2,probe/1]).
read(B,N) -> scan(input(B),limit(N)).
input(<<_:1/binary,B/binary>>) -> B;
input(_) -> false.
finish(Data) -> parts(Data,<<";">>).
limit(N) when is_integer(N) -> N;
limit(_) -> all.
scan(_,0) -> false;
scan(<<42:16,0:1,_:7,L:16,_/binary>>=B,_) when L >= 5 ->
    case B of
        <<Chunk:L/binary,_/binary>> ->
            <<_:5/binary,Data/binary>> = Chunk,
            finish(Data);
        _ -> false
    end;
scan(<<_:24,L:16,_/binary>>=B,N) when L >= 5 ->
    Pad = (4 - (L rem 4)) rem 4,
    case B of
        <<_:L/binary,_:Pad/binary,T/binary>> ->
            scan(T,if N == all -> N; true -> N-1 end);
        _ -> false
    end;
scan(_,_) -> false.
probe(B) -> take(2,B,ok).
take(0,B,_) -> [B];
take(N,B,P) ->
    [H|T] = produce(B,P),
    [H | case T of [] -> []; [R] -> take(N-1,R,P) end].
produce(B,_) -> B.
parts(B,P) -> loop(3,B,P).
loop(0,B,_) -> [B];
loop(N,B,P) ->
    [H|T] = binary:split(B,P),
    [H | case T of
        [] -> T;
        [R] -> loop(N-1,R,P)
    end].
