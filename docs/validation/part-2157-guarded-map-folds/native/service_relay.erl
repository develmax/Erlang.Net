-module(service_relay).
-export([invoke/3,checked/3,wrap/0]).
invoke(Service,Method,Arg) ->
    try Service:Method(Arg) of Value -> Value
    catch exit:{absent,_} -> unavailable end.
checked(Service,Method,Arg) ->
    try Service:Method(Arg) of Value -> Value
    catch exit:{absent,Arg} -> unavailable end.
wrap() ->
    try lists:flatten(lists:map(fun(X) -> X:module_info() end, source())) of Value -> Value
    catch exit:{absent,_} -> unavailable end.
source() -> exit({absent,test}).
