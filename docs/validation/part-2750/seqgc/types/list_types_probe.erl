%% Project the pinned OTP compiler's list import rules onto concrete and
%% unknown arguments. No system packages, code patches or local overrides.
-module(list_types_probe).
-export([run/0]).

run() ->
    Inputs = [{empty, []}, {proper, [x]}, {improper, [x|tail]}, {integer, 3},
              {unary, fun(X) -> X end}, {binaryfun, fun(X,Y) -> {X,Y} end},
              {atom, not_a_list}, {tuple, {a,b}}, {pairs, [{a,b}]}],
    Types = [{unknown,any}|[{Key,beam_types:make_type_from_value(V)} || {Key,V} <- Inputs]],
    Groups = [{1,[append,droplast,flatten,reverse,sort,usort,unzip]},
              {2,[append,subtract,all,any,member,prefix,suffix,dropwhile,duplicate,
                  filter,map,takewhile,zip,partition,search,splitwith]},
              {3,[keymember,keyfind,foldl,foldr,mapfoldl,mapfoldr,zipwith]}],
    Rows = [row(F,As) || {N,Fs} <- Groups, F <- Fs, As <- inputs(N,Types)],
    ok = file:write_file("list-types.tsv",Rows),
    io:format("~B ~B~n",[length(Types),length(Rows)]).

inputs(0,_) -> [[]];
inputs(N,T) -> [[X|Xs] || X <- T, Xs <- inputs(N-1,T)].

row(F,As) ->
    Args = [T || {_,T} <- As],
    Answer = beam_call_types:will_succeed(lists,F,Args),
    io_lib:format("~s\t~B\t~s\t~s~n",[F,length(As),Answer,string:join([atom_to_list(K)||{K,_}<-As],"\t")]).
