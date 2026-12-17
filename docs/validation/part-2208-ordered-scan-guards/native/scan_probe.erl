-module(scan_probe).
-export([start/1,take/2,encode/2,raw/1]).
start(L) -> first(L,[]).
first([X|T],A) when 65=<X,X=<70;48=<X,X=<57 -> take(T,[X|A]);
first(_,_) -> failed.
take([X|T],A) when 65=<X,X=<70;48=<X,X=<57;X==45 -> take(T,[X|A]);
take([42|T],A) -> {list_to_atom(lists:reverse(A)),T};
take(_,_) -> failed.
encode([],A) -> lists:reverse(A);
encode([33,X,Y|T],A) -> encode([digit(X)*8+digit(Y)|T],A);
encode([H|T],A) when 65=<H,H=<70;48=<H,H=<57 -> encode(T,[H|A]);
encode([H|T],A) when H==45;H==46 -> encode(T,[H|A]);
encode([H|T],A) when 0=<H,H=<63 ->
    {X,Y}=parts(H),
    encode(T,[Y,X,33|A]);
encode([_|_],_) -> failed.
digit(X) when X>=48, X=<55 -> X-48.
parts(H) when H<64 ->
    <<X:3,Y:3>> = <<H:6>>,
    {to_char(X),to_char(Y)}.
to_char(X) when 0=<X,X=<4 -> X+48;
to_char(5) -> 97;
to_char(6) -> 98;
to_char(7) -> 99.
raw(X) when 0=<X,X=<4 -> X+48;
raw(5) -> 97;
raw(6) -> 98;
raw(7) -> 99.
