-module(spine_probe).
-export([make_slots/0, too_few_slots/0, flatten_rows/1, collect_rows/2]).
attach_slot(X,Y) -> {Y,X}.
make_slots() ->
    [A,B] = [attach_slot(X,red) || X <- [one,two]],
    [C,D] = [attach_slot(X,blue) || X <- [three,four]],
    {slots,D,A,B,C}.
too_few_slots() ->
    [A,B] = [attach_slot(X,red) || X <- [one]],
    [C,D] = [attach_slot(X,blue) || X <- [three,four]],
    {slots,D,A,B,C}.
read_rows({rows,R}) -> R.
flatten_rows({container,Input,_}) ->
    #{K => V || {Cells,_} <- read_rows(Input), {K,V} <- Cells}.
check_rows(exact,[{K,[{_,{_,K}}]}]) -> true;
check_rows(Goal,Rows) -> Goal =:= Rows.
collect_rows({container,Goal,_} = Original,Source) ->
    Input = read_rows(Source),
    Groups = [{Key,[Cell || {_,{_,K}} = Cell <- Input, K =:= Key]} ||
              Key <- lists:usort([Key || {_,{_,Key}} <- Input])],
    true = check_rows(Goal,Groups),
    Original.
