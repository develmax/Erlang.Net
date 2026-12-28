%% The suite bodies themselves come unmodified from OTP-29.2.1, compiled
%% with export_all to call individual test functions for just one backend.
-module(collection_suite).
-export([run/2]).

run(array, Name) ->
    apply(array_SUITE,Name,[[]]);
run({Mod,Size}, Name) when Mod =:= dict; Mod =:= gb_trees ->
    rand:seed(exsplus, {19,2,42}),
    M = dict_test_lib:new(Mod,
          fun(X,Y) -> lists:sort(Mod:to_list(X)) =:= lists:sort(Mod:to_list(Y)) end),
    Input = [{K rem 97,{value,K}} || K <- lists:seq(1,Size)],
    Args = case Name of
        create_1 -> [M];
        _ -> [Input,M]
    end,
    case Name of
        iter_tree -> dict_SUITE:iter_tree(M,Size);
        _ ->
            D = apply(dict_SUITE,Name,Args),
            lists:sort(Mod:to_list(D))
    end;
run(Version, Name) ->
    rand:seed(exsplus, {19,2,42}),
    Options = [{version,Version}],
    {SetModule,M} = case Version of
        gb_sets ->
            {gb_sets,sets_test_lib:new(gb_sets,
                fun(X,Y) -> gb_sets:to_list(X) == gb_sets:to_list(Y) end)};
        _ ->
            {sets,sets_test_lib:new(sets,
                fun(X,Y) -> lists:sort(sets:to_list(X)) =:= lists:sort(sets:to_list(Y)) end,
                fun() -> sets:new(Options) end,
                fun(L) -> sets:from_list(L,Options) end)}
    end,
    Input = [1,2,3,4,5,6,7,a,8,b,9,c,1,10,11,17,33,49,65],
    Args = case Name of
        create_1 -> [M];
        is_set_1 -> [M];
        is_empty_1 -> [M];
        subtract_empty -> [M];
        _ -> [Input,M]
    end,
    case Name of
        iter_set -> sets_SUITE:iter_set(M,16);
        _ ->
            Set = apply(sets_SUITE,Name,Args),
            lists:sort(SetModule:to_list(Set))
    end.
