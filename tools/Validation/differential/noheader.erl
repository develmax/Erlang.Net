-module(noheader).
-export([value/0]).
-include_lib("sample/include/absent.hrl").
value() -> wrong.
