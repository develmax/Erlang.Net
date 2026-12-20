-module(missing).
-export([value/0]).
-include("absent.hrl").
value() -> 0.
