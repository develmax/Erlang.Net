-module(checked_bits).
-export([packed/1,other/1]).
packed(T) ->
    [begin A=element(3,T), if A =:= none -> absent; true -> present end end, marker,
     begin B=element(2,T), C=iolist_to_binary(B), D=byte_size(C), if D =:= 2 -> C end end |
     begin E=element(3,T), if E =:= none -> [];
                                E bsr 5 =:= 0 -> <<E:5>>;
                                true -> exit({problem,{range,E}}) end end].
other(T) ->
    [begin A=element(3,T), if A =:= none -> absent; true -> present end end,
     begin B=element(2,T), C=iolist_to_binary(B), D=byte_size(C), if D =:= 1 -> C end end |
     begin E=element(3,T), if E =:= none -> [];
                                E bsr 5 =:= 0 -> <<E:8>>;
                                true -> exit({problem,{range,E}}) end end].
