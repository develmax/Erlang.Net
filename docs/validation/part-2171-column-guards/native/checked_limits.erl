-module(checked_limits).
-export([read/1, loose/1]).
read(T) ->
    {_,Line,Text}=T,
    case Text of
        "a" -> 7;
        "b" -> 99;
        Input ->
            R = bound(Input,1,5),
            if R =/= 2 andalso R =/= 4 -> R;
               true -> fail(Line,{reserved,R})
            end
    end.
loose(T) ->
    {_,Line,Text}=T,
    case Text of
        "a" -> 7;
        "b" -> 99;
        Input ->
            R = unknown(Input,1,5),
            if R =/= 2 andalso R =/= 4 -> R;
               true -> fail(Line,{reserved,R})
            end
    end.
bound(Input,Min,Max) ->
    case Input of
        Val when is_integer(Val) ->
            if is_integer(Min) andalso Val >= Min ->
                if is_integer(Max) andalso Val =< Max -> Val;
                   Max =:= infinity -> Val;
                   true -> fail(0,{large,Val,Max})
                end;
               true -> fail(0,{small,Val,Min})
            end;
        _ -> fail(0,invalid)
    end.
unknown(X,_,_) -> X.
fail(L,R) -> throw({L,R}).
