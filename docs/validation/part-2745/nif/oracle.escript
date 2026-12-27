#!/usr/bin/env escript
%%! +S 2:2 -pa .
-mode(compile).

main(_) ->
    Root = "./nif_missing/",
    false = filelib:is_dir(Root),
    B = list_to_binary(Root),
    A = Root ++ "module",
    Utf8 = Root ++ [16#e9,16#436,16#4e2d,16#1f9ea],
    Names = [{ascii, A},
             {binary, list_to_binary(A)},
             {suffix, A ++ ".dll"},
             {nested, [Root,[[],[$m],[]],"odule"]},
             {utf8, Utf8},
             {utf8_bytes, unicode:characters_to_binary(Utf8)},
             {latin1, <<B/binary,255>>},
             {mixed_bytes, <<B/binary,195,169,255>>},
             {surrogate_bytes, <<B/binary,237,160,128>>},
             {quote, Root ++ "module'42"},
             {boundary_low, sized(Root,4091)},
             {boundary_high, sized(Root,4092)},
             {boundary_higher, sized(Root,4093)},
             {boundary_utf8, sized(Root,4090) ++ [16#E9]},
             {boundary_binary, list_to_binary(sized(Root,4092))},
             {nul_start, <<0, B/binary>>},
             {nul_end, <<B/binary,0>>},
             {nul_middle, <<B/binary,0,255>>},
             {nul_list, [Root,[0]]},
             {bitstring, <<B/binary,3:4>>},
             {improper, [Root|1]},
             {binary_in_list, [Root,<<"x">>]},
             {negative, [Root,-1]},
             {surrogate, [Root,16#d800]},
             {overflow, [Root,16#110000]},
             {bignum, [Root,1 bsl 120]},
             {atom, invalid}],
    Cases = [{Id,direct,F} || {Id,F} <- Names] ++
            [{Id,Route,F} || Route <- [apply_constant,apply_dynamic,indirect,non_tail,variadic,fun_literal,fun_apply],
                             {Id,F} <- [{ascii,A},{nul_end,<<B/binary,0>>}]],
    Args = {info,42},
    Rows = [{Id,Route,File,Args,capture(Route,File,Args)} || {Id,Route,File} <- Cases],
    lists:foreach(fun({Id,Route,_,_,Value}) ->
        io:format("~w ~w ~w~n",[Route, Id, category(Value)])
    end, Rows),
    ok = file:write_file("oracle.etf",term_to_binary(Rows)).

sized(Root,Bytes) ->
    Root ++ lists:duplicate(Bytes-length(Root),$a).

capture(Route,File,Args) ->
    try
        case Route of
            apply_dynamic -> nif_error_probe:apply_dynamic(erlang,load_nif,File,Args);
            non_tail -> nif_error_probe:non_tail(erlang,load_nif,File,Args);
            variadic -> nif_error_probe:variadic([File,Args]);
            _ -> apply(nif_error_probe,Route,[File,Args])
        end
    catch
        Class:Reason:Stack -> {Class,Reason,hd(Stack)}
    end.

category({wrapped,Result}) -> category(Result);
category({error,{Category,_}}) -> Category;
category({error,badarg,_}) -> badarg.

