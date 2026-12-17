-module(list_offsets).
-export([shift/2,cut/3,walk/3,group/3]).
shift(_R,[0|T]) -> [0|T];
shift(R,[H|T]) -> [(H bsl R)|T].
cut(Type,0,_) -> [Type];
cut(Type,O,[H|T]) -> [H|cut(Type,O-1,T)].
walk(Type,Offset,IDs) -> walk(Type,Offset,IDs,0,[]).
walk(Type,Offset,[ID|IDs],Bp,Acc) ->
    Sz = length(ID),
    Left = Offset - Bp,
    case Left >= Sz of
        true -> walk(Type,Offset,IDs,Bp+Sz,[ID|Acc]);
        false -> [cut(Type,Left,ID)|Acc]
    end.
group(Type,Offset,IDs) -> group(Type,Offset,IDs,0,[]).
group(Type,Offset,[ID|IDs],Bp,Acc) ->
    Sz = length(ID),
    Left = Offset - Bp,
    case Left > Sz of
        true -> group(Type,Offset,IDs,Bp+Sz,[ID|Acc]);
        false ->
            X=cut(Type,Left,ID),
            {[X|Acc],IDs,Bp+Sz}
    end.
