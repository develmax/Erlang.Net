-module(nested).
-export([value/0]).
-include("sub/outer.hrl").
value() -> ?INNER.
