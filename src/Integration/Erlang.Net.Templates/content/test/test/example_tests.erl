-module(example_tests).
-include_lib("eunit/include/eunit.hrl").

sum_test() ->
    ?assertEqual(42, 40 + 2).
