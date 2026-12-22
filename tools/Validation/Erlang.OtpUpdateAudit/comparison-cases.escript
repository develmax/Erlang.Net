#!/usr/bin/env escript
%%! +S 2:2
-mode(compile).

main([Output]) ->
    {module,erts_internal} = code:ensure_loaded(erts_internal),
    Terms = [-3,-0.0,0,0.0,1,1.0,2.5,1 bsl 80,1.0e30,a,b,{}, {1}, {1.0},
             [], [a], [1|b], [1.0|b], <<>>, <<255>>, <<0,0>>, <<1:1>>,
             {<<1:1>>}, {<<0:2>>}, #{}, #{a=>1}, #{a=>1.0}, #{1=>true},
             #{1.0=>true}, #{a=>1,b=>2}, #{a=>2,b=>1}],
    Values = case erlang:function_exported(erts_internal,cmp_term,4) of
        true -> [[A,B,E,Q,erts_internal:cmp_term(A,B,E,Q)] ||
                    A <- Terms, B <- Terms, E <- [false,true], Q <- [false,true]];
        false -> []
    end,
    ok = file:write_file(Output,term_to_binary(Values),[exclusive]),
    ok = file:write_file(Output ++ ".arity",integer_to_binary(case Values of [] -> 2; _ -> 4 end),[exclusive]),
    %% Deliberately incomplete init and an external call for negative startup tests.
    lists:foreach(fun(Name) ->
        Body = case Name of
            otp_update_probe -> "probe() -> otp_update_missing:call().";
            _ -> "probe() -> ok."
        end,
        {ok,Tokens,_} = erl_scan:string(Body),
        {ok,Probe} = erl_parse:parse_form(Tokens),
        {ok,Name,Beam} = compile:noenv_forms([{attribute,1,module,Name},
                                           {attribute,1,export,[{probe,0}]},Probe],[binary]),
        ok = file:write_file(Output ++ "." ++ atom_to_list(Name),Beam,[exclusive])
    end,[init,otp_update_probe,otp_update_missing]),
    io:format("~p comparison cases~n",[length(Values)]).
