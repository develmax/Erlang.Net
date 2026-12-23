-module(math_tests).
-include_lib("eunit/include/eunit.hrl").

sum_test() ->
    ?assertEqual(3, arithmetic:add(1, 2)),
    {sum, 3}.

group_test_() ->
    [?_assertEqual(3, arithmetic:add(2, 1)), ?_assert(true)].
