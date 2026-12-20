-module(library).
-export([value/0]).
-include_lib("sample/include/lib.hrl").
value() -> ?LIB.
