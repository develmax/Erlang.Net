#!/usr/bin/env escript
%%! +S 2:2
-mode(compile).
main([Input, Output]) ->
    {ok, Bytes} = file:read_file(Input),
    #{<<"selectable">> := Names, <<"exports">> := Exports, <<"samples">> := Samples,
      <<"failures">> := Failures} = json:decode(Bytes),
    Pairs = [{1,1.0},{-0.0,0.0},{<<255>>,<<0,0>>},{{2,a},{2,b}},{[a,b],[a,b]},{7,-3}],
    Base = #{<<"code:objfile_extension">> => code:objfile_extension(),
                 <<"erl_parse:abstract">> => erl_parse:abstract({ok,17}),
                 <<"io_lib:format">> => io_lib:format("~B",[17]),
                 <<"erlang:is_builtin">> => erlang:is_builtin(erts_internal,cmp_term,4),
                 <<"io:printable_range">> => io:printable_range(),
                 <<"dets:info">> => dets:info(otp_update_missing_table),
                 <<"erts_internal:cmp_term">> => erts_internal:cmp_term(1,1.0),
                 <<"lists:reverse">> => lists:reverse([a,b],[c]),
                 <<"queue:reverse">> => queue:reverse({[c],[a,b]}),
                 <<"ordsets:union">> => ordsets:union([a,b],[b,c]),
                 <<"string:uppercase">> => string:uppercase("Hello"),
                 <<"re:version">> => re:version(),
                 <<"re:run">> => re:run("abc123","^[a-z]+")},
    Expected = case erlang:function_exported(erts_internal,cmp_term,4) of
        true ->
            Cmp = [erts_internal:cmp_term(A,B,E,Q) || {A,B} <- Pairs, E <- [false,true], Q <- [false,true]],
            Errors = [try erts_internal:cmp_term([a,b],[a,b],E,Q) catch error:Reason -> Reason end ||
                {E,Q} <- [{0,true},{false,1}]],
            Base#{<<"erts_internal:cmp_term/4">> => Cmp ++ Errors};
        false -> Base
    end,
    true = maps:size(Expected) =:= maps:size(Samples),
    Results = maps:map(fun(Key, Value) ->
        binary_to_term(base64:decode(maps:get(Key,Samples)),[safe]) =:= Value
    end, Expected),
    Beams = filelib:fold_files(code:root_dir(), "\\.beam$", true, fun(F,A) -> [F|A] end, []),
    Actual = lists:foldl(fun(F, Acc) ->
        {ok, {M, [{exports, Fs}]}} = beam_lib:chunks(F,[exports]),
        Name = atom_to_binary(M),
        case lists:member(Name, Names) of
            true ->
                Ref = lists:sort([iolist_to_binary([atom_to_binary(N),"/",integer_to_binary(A)]) ||
                                  {N,A} <- Fs, N =/= module_info]),
                Registered = maps:get(Name, Exports, []) -- [<<"module_info/0">>, <<"module_info/1">>],
                Row = case maps:find(Name,Failures) of
                    {ok,Reason} -> #{failure => Reason};
                    error -> #{missing => Ref -- Registered, extra => Registered -- Ref,
                               matched => length(Ref) - length(Ref -- Registered)}
                end,
                Acc#{Name => Row};
            false -> Acc
        end
    end, #{}, Beams),
    Missing = Names -- maps:keys(Actual),
    ok = file:write_file(Output, json:encode(#{images => length(Beams), modules => Actual,
                                              failures => Failures, absent => Missing, samples => Results}), [exclusive]),
    io:format("~p selectable modules, ~p images, ~p~n", [length(Names),length(Beams),Results]),
    true = lists:all(fun(X) -> X end, maps:values(Results)),
    true = Names =/= [],
    true = lists:sort(Names) =:= lists:sort(maps:keys(Exports)),
    [] = Missing,
    0 = maps:size(Failures),
    case [M || {M, Row} <- maps:to_list(Actual),
               maps:get(missing,Row) =/= [] orelse maps:get(extra,Row) =/= []] of
        [] -> ok;
        Mismatches ->
            io:format(standard_error, "Export mismatch in ~p~n", [Mismatches]),
            halt(1)
    end.
