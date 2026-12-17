-module(arm_constants).
-export([run/0,emit/2,bound/1,repeated/0]).
run() ->
    case whereis(arm_constants_unused) of
        undefined ->
            X={first,[item]},
            _=arm_constants:emit(first,X),
            Y={last,X},
            _=arm_constants:emit(second,Y),
            done;
        _ -> skip
    end.
emit(K,V) -> put(events,[{K,V}|get(events)]).
bound(X) ->
    case whereis(arm_constants_unused) of
        undefined ->
            X={first,[item]},
            _=arm_constants:emit(first,X),
            done;
        _ -> skip
    end.
repeated() ->
    case whereis(arm_constants_unused) of
        undefined ->
            X={first,[item]},
            _=arm_constants:emit(first,X),
            X={different,[]},
            _=arm_constants:emit(second,X),
            done;
        _ -> skip
    end.
