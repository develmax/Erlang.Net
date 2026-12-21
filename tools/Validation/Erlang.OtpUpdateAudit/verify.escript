#!/usr/bin/env escript
%%! +S 2:2
-mode(compile).
main([Input, Output]) ->
    {ok, Bytes} = file:read_file(Input),
    #{<<"selectable">> := Names, <<"exports">> := Exports, <<"samples">> := Samples,
      <<"failures">> := Failures} = json:decode(Bytes),
    Expected = #{<<"lists:reverse">> => lists:reverse([a,b],[c]),
                 <<"queue:reverse">> => queue:reverse({[c],[a,b]}),
                 <<"ordsets:union">> => ordsets:union([a,b],[b,c]),
                 <<"string:uppercase">> => string:uppercase("Hello"),
                 <<"re:version">> => re:version(),
                 <<"re:run">> => re:run("abc123","^[a-z]+")},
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
    true = lists:all(fun(X) -> X end, maps:values(Results)).
