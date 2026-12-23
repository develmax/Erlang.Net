-module(orders).
-export([main/1]).

main([_Customer]) ->
    pricing:total(21, 2);
main(_) ->
    {error, expected_one_customer}.
