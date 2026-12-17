-module(bit_tree).
-export([pack/4,combine/3,repeat/3,branch/2]).
pack(A,B,C,D) -> (A bsl 24) bor (B bsl 16) bor (C bsl 8) bor D.
combine(A,B,C) -> (A bsl 8) bxor (B bsl 3) bxor C.
repeat(A,B,C) -> (A bsl 2) bor (B bsl 1) bor (A band C).
branch(A,B) when is_integer(A) -> (A bsl 1) bor B;
branch(_,_) -> error.
