-module(river).
-export([value/0]).
value() -> [X*X || X <- [1,2,3,4], X rem 2 =:= 0].
