-module(bit_parts).
-export([run/0,dual/0,keep/0]).
run() ->
    X=next(a),
    [(X bsr 10) band 31, (X bsr 5) band 31, X band 31].
dual() ->
    A=next(a),
    B=next(b),
    [(B bsr 8) band 255,B band 255,(A bsr 4) band 15,A band 15].
keep() ->
    X=next(a),
    [(X bsr 8) band 255,X band 255,X].
next(Key) -> put(order,[Key|get(order)]), get(Key).
