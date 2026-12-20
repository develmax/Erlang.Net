-module(fallback).
-export([value/0]).
value() -> pick(<<5,1>>).
pick(<<N:8,M:8>>) when M > N -> wrong;
pick(_) -> smaller.
