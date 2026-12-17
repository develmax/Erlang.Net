-module(unpack_fields).
-export([run/1]).
run(List) ->
    lists:map(fun Fold(#{payload:={K,V}}=Item) when K =:= item; K =:= wrap ->
                      Fold(Item#{payload:=V});
                  Fold(#{label:=Label,payload:=Payload,quality:=Quality}) ->
                      lists:sublist(Label,Payload,Quality)
              end,List).
