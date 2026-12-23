-module(fixture_tests).
-include_lib("eunit/include/eunit.hrl").

addition_test_() ->
    {setup, fun() -> 40 end, fun(40) -> ok end,
     fun(N) -> [?_assertMatch(42, arithmetic:add(N, 2))] end}.
