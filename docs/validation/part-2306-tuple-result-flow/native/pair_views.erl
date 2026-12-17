-module(pair_views).
-export([map/1,forward/2,unknown/2,echo/2]).
-record(frame,{left,flag,right}).
map(X) ->
    case extract(X) of
        {A,B,C} -> {A,B,adjust(C)};
        Other -> Other
    end.
extract({wrap,X}) -> X.
adjust(X) -> X + 1.
forward(F,Context) ->
    {L,R}=both(F#frame.left,F#frame.right),
    finish(F,L,R,Context).
unknown(F,Context) ->
    {L,R}=pair_views:echo(F#frame.left,F#frame.right),
    finish(F,L,R,Context).
echo(X,_) -> X.
finish(F,L,R,Context) -> {F,L,R,Context}.
both(A,B) ->
    case {part(A),part(B)} of
        {{_,_},{_,_}}=Pair -> Pair;
        {{X,Y},V} -> {{X,Y},{V,Y}};
        {V,{X,Y}} -> {{V,Y},{X,Y}};
        {X,Y} -> {{X,missing},{Y,missing}}
    end.
part({K,V}) -> {K,V};
part(A) -> A.
