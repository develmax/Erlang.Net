-module(service_relay).
-export([invoke/3,checked/3]).
invoke(Service,Method,Arg) ->
    try Service:Method(Arg) of Value -> Value
    catch exit:{absent,_} -> unavailable end.
checked(Service,Method,Arg) ->
    try Service:Method(Arg) of Value -> Value
    catch exit:{absent,Arg} -> unavailable end.
