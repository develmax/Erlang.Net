-module(checked_octets).
-export([simple/1,more/1,rejected/1]).
simple(T) ->
    [begin A=element(3,T), if A =:= none -> absent; true -> present end end, before,
     begin B=element(2,T), C=iolist_to_binary(B), D=byte_size(C), if D =:= 2 -> C end end |
     begin E=element(3,T), if E =:= none -> []; true -> lists:reverse(E) end end].
more(T) ->
    [begin A=element(4,T), if A =:= none -> absent; true -> present end end,
     begin B=element(2,T), C=iolist_to_binary(B), D=byte_size(C), if D =:= 1 -> C end end,
     begin E=element(3,T), lists:reverse(E) end |
     begin F=element(4,T), if F =:= none -> []; true -> lists:reverse(F) end end].
rejected(T) ->
    [begin A=element(3,T), if A =:= none -> absent; true -> present end end,
     begin B=element(2,T), C=iolist_to_binary(B), D=byte_size(C), if D =:= 1 -> B end end |
     begin E=element(3,T), if E =:= none -> []; true -> lists:reverse(E) end end].
