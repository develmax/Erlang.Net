-module(repeated).
-export([value/0]).
value() -> case {1,1} of {X,X} -> same; _ -> wrong end.
