-module(twice).
-export([value/0]).
value() -> case {1,2} of {X,X} -> wrong; _ -> distinct end.
