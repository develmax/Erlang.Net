-module(pricing).
-export([total/2]).

total(Price, Quantity) ->
    Price * Quantity.
