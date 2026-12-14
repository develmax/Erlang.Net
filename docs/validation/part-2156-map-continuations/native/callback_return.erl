-module(callback_return).
-export([make/4]).
make(I,Key,Hit,Miss) ->
    fun(Id,Row) ->
        case element(I,Row) of
            active -> apply_effect(Key,Id), Hit(Id);
            _ -> Miss(Id), ok
        end
    end.
apply_effect(K,V) -> put(K,V).
