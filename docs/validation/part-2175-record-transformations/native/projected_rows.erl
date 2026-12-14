-module(projected_rows).
-export([projected/2, guarded_field/2, combined_fields/2, seeded_rows/2]).
-record(option,{mode}).
-record(row,{first,second,last = none}).
-record(pair,{left,right}).
projected(L,M) -> collect_rows(L,[],#option{mode=M}).
collect_rows([],A,_) -> lists:reverse(A);
collect_rows([H|T],A,S) ->
    case map_row(H,S) of
        {_,skip} when S#option.mode =:= reject -> error({rejected,H});
        {_,skip} when S#option.mode =:= pass -> collect_rows(T,A,S);
        {_,skip} -> collect_rows(T,A,S);
        Mapped -> collect_rows(T,[Mapped|A],S)
    end.
map_row({Key,Value},State) ->
    Output = case Key of
        omit -> skip;
        one -> {State,Value};
        many -> [Item || Item <- Value]
    end,
    {Key,Output}.
tagged(fail,_) -> error(failed);
tagged(X,S) -> {S,X}.
guarded_field(#row{first=X},S) ->
    R = case X of none -> none; _ -> tagged(X,S) end,
    #row{first=R}.
combined_fields(#row{first=X,second=Y,last=Z},S) ->
    R = case Z of none -> none; _ -> [tagged(Item,S) || Item <- Z] end,
    #row{first=tagged(X,S),second=tagged(Y,S),last=R}.
seeded_rows(#pair{left=X,right=Y},S) ->
    ok,
    #pair{left=[tagged(Item,S) || Item <- X],right=attach_rows(Y,[],S)}.
attach_rows([],A,_) -> lists:reverse(A);
attach_rows([H|T],A,S) -> attach_rows(T,[tagged(H,S)|A],S).