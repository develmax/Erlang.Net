-module(wire_matrix).
-export([lookup/3]).
lookup(unpack,a,<<11,12,2>>) -> 2;
lookup(unpack,b,<<11,12,2>>) -> 2;
lookup(unpack,b,<<11,12,5>>) -> 5;
lookup(pack,a,2) -> <<11,12,2>>;
lookup(pack,b,2) -> <<11,12,2>>;
lookup(pack,b,5) -> <<11,12,5>>;
lookup(_,_,_) -> erlang:error(missing).
