-module(mapped_tail).
-export([parts/1, alias/1]).
parts({K,Line,Data}) ->
    case string:tokens(Data, ",") of
        [A,B,C,D] ->
            P = tagged({K,Line,A},1,9),
            Q = tagged({K,Line,B},2,8),
            R = tagged({K,Line,C},3,7),
            S = tagged({K,Line,D},4,6),
            [P,Q,R,S];
        _ -> fail(Line,{malformed,Data})
    end.
alias({K,Line,Data}=Whole) ->
    case string:tokens(Data, ",") of
        [A,B,C,D] ->
            P = tagged({K,Line,A},1,9),
            Q = tagged({K,Line,B},2,8),
            R = tagged({K,Line,C},3,7),
            S = tagged({K,Line,D},4,6),
            [P,Q,R,S];
        _ -> retain(Whole)
    end.
tagged({K,Line,Part},Min,Max) -> {Part,K,Line,Min,Max}.
fail(Line,What) -> {Line,What}.
retain(X) -> {other,X}.
