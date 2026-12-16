-module(projected_flags).
-export([run/1,two/1,open/1,different/1]).
run(T) ->
    [begin A=element(3,T), if A =:= none -> <<0:1>>; true -> <<1:1>> end end,
     begin B=element(2,T), lists:reverse(B) end |
     begin C=element(3,T), if C =:= none -> []; true -> lists:reverse(C) end end].
two(T) ->
    [begin A=element(4,T), if A =:= none -> absent; true -> present end end,
     begin B=element(2,T), lists:reverse(B) end,
     begin C=element(3,T), lists:reverse(C) end |
     begin D=element(4,T), if D =:= none -> []; true -> lists:reverse(D) end end].
open(T) ->
    [begin A=element(2,T), if A =:= none -> absent; true -> present end end,
     begin B=element(3,T), lists:reverse(B) end |
     begin C=element(2,T), if C =:= none -> []; true -> lists:reverse(C) end end].
different(T) ->
    [begin A=element(3,T), if A =:= none -> absent; true -> present end end,
     begin B=element(2,T), lists:reverse(B) end |
     begin C=element(4,T), if C =:= none -> []; true -> lists:reverse(C) end end].
