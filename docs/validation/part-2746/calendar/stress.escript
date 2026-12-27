#!/usr/bin/env escript
%%! +S 2:2
-mode(compile).
main([Directory]) ->
    {ok,calendar_contract_probe,Image} = compile:file("tests/Erlang.Tests/Resources/Beam/calendar_contract_probe.erl",[deterministic,binary,report]),
    {module,calendar_contract_probe} = code:load_binary(calendar_contract_probe,"calendar_contract_probe.erl",Image),
    ok = file:write_file(filename:join(Directory,"calendar_contract_probe.beam"),Image,[exclusive]),
    rand:seed(exsss,{7,33,41}),
    Years = [-1 bsl 220,-400,-1,0,1,4,400,9999,1 bsl 110,1 bsl 220],
    Dates = [{lists:nth(rand:uniform(length(Years)),Years),rand:uniform(60)-30,rand:uniform(58)} || _<-lists:seq(1,55)],
    Epoch = {{1970,1,1},{0,0,0}},
    Invalid = [0.5,1.0,-123.5,-0.0,[],{},{a},#{},1 bsl 1000,bad,<<1:1>>],
    DateCases = [{F,[D]} || D<-Dates,F<-[valid_date,date_to_gregorian_days,iso_week_number,day_of_the_week]]
        ++ [{F,[D]} || V<-Invalid,D<-[{V,1,1},{V,3,1},{0,V,1},{0,1,V}], F<-[date_to_gregorian_days,iso_week_number]]
        ++ [{F,[D]} || V<-Invalid,D<-[{{2000,1,1},{V,2,3}},{{V,1,1},{1,2,3}}],F<-[datetime_to_gregorian_seconds,universal_time_to_system_time]]
        ++ [{time_difference,[Epoch,D]} || V<-Invalid,D<-[{{2000,1,1},{V,2,3}},{{V,1,1},{1,2,3}}]]
        ++ [{F,[S]} || S<-Invalid, F<-[seconds_to_time,seconds_to_daystime,gregorian_days_to_date,gregorian_seconds_to_datetime]]
        ++ [{F,[S]} || S<-[rand:uniform(1 bsl 511) - (1 bsl 510) || _<-lists:seq(1,90)],
            F<-[gregorian_days_to_date,gregorian_seconds_to_datetime]],
    Mutate = fun(S) ->
      {H,[_|T]}=lists:split(rand:uniform(length(S))-1,S),
      H++[lists:nth(rand:uniform(11)," q0-+Z.6:9t")|T]
    end,
    Ms=[{unit,millisecond}],
    Z=[{offset,"Z"}],
    Inputs=[["0000-01-01T00:00:00Z","-0001-02-29T12:31:41.999999999Z","2024-01-01Q00:00:00+02:00","1980-11-01T22:41:19.5-05"]|| _ <- lists:seq(1,35)],
    Options=[[{unit,U}|Z]|| U<-[0,1,2,1000,second,millisecond,nanosecond,perf_counter,native,seconds,milli_seconds,bad,none]]
     ++ [[{offset,O}] || O<-[[],[43,48,48|bad],[43,48,49,$:,48,48|tail],[43,49],1.0,<<"Z">>,<<1:1>>,-1,1,99*3600,100*3600,1 bsl 120]]
     ++ [[{offset,"Z"},{time_designator,T},{return,binary}]|| T<-[<<>>,<<"X">>,"XYZ",[$F|<<>>],-1,256,1,123.5,10000,bad]]
     ++ [[{unit,second}|bad],[{unit,millisecond}|bad],[{unit,second},{offset,"Z"}|bad],[{unit,second,x},{unit,millisecond}],[unit],[offset],[],bad],
    Rfc = [{rfc3339_to_system_time,[S,Ms]} || Str <- lists:append(Inputs), V <- [Mutate(Str)],S<-[V,list_to_binary(V)]]
       ++ [{rfc3339_to_system_time,["1970-01-01T00:00:00"++Tail,Ms]} || Tail<-["",".Z","..Z","1Z",".1Z","1..2Z",".9999999999999999999999Z",".0Z",".23zZ",[300],".44T12:00","-24:-1","Z0000"]]
       ++ [{F,[Time,Opt]} || Opt<-Options, {F,Time}<-[{rfc3339_to_system_time,"2000-02-28T23:59:60.1234567Z"},
          {system_time_to_rfc3339,0},{system_time_to_rfc3339,-1},{system_time_to_rfc3339,1.0}]]
       ++ [{system_time_to_rfc3339,[Ts,[{unit,U},{offset,O}]]} || O<-["Z","+23:59",-4200],U<-[millisecond,microsecond,nanosecond,native], Ts<-[-999999999,-1000000,-1,0,1,999999999]],
    save(Directory,"calendar_contract.etf",DateCases),
    save(Directory,"calendar_local.etf",Rfc).
save(Directory,File,Cases)->
    Rows=[{F,A,observe(F,A)}||{F,A}<-Cases],
    io:format("~s ~p~n",[File,length(Rows)]),
    file:write_file(filename:join(Directory,File),term_to_binary(Rows),[exclusive]).
observe(F,A) ->
    {Pid,Ref} = spawn_monitor(calendar_contract_probe,worker,[self(),F,A]),
    receive
        {'DOWN',Ref,process,Pid,Reason} -> error({failed,F,A,Reason});
        Value ->
            receive
                {'DOWN',Ref,process,Pid,normal} -> Value
            after 10000 -> error({no_exit,F,A})
            end
    after 10000 -> error({no_response,F,A})
    end.
