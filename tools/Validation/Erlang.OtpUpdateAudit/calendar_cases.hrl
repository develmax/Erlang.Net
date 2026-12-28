%% The stable set also feeds the checked-in complete-stack regression fixture.
calendar_cases() ->
    Huge = 1 bsl 180,
    Dates = [{0,1,1},{0,2,29},{0,3,1},{-1,12,31},{-4,2,29},{-100,2,29},
             {-400,2,29},{-401,1,1},{-9999,1,1},{1900,2,29},{1970,1,1},
             {2000,2,29},{2005,1,1},{2007,1,1},{2008,12,29},{2020,12,31},
             {2021,1,1},{9999,12,31},{20000000,1,1},{Huge,3,1},{-Huge,1,1},
             {2024,0,1},{2024,13,1},{2024,4,31},{2024,1,0},{1,2,bad},
             {0,1,1.0},{1.5,1,1},{2020,2.5,1},{bad,3,1},{1,bad,1}],
    Epoch = {{1970,1,1},{0,0,0}},
    Prior = {{1969,12,31},{23,59,59}},
    DateTimes = [Epoch,Prior,{{0,1,1},{0,0,0}},{{-400,2,29},{12,0,0}},
                 {{-Huge,1,1},{23,59,59}},{{2023,2,29},{24,0,0}},
                 {{2023,1,0},{0,0,0}},{bad,bad},bad],
    Seconds = [-Huge,-86401,-86400,-86399,-1,0,1,59,60,3599,3600,86399,
               86400,86401,Huge,0.25,-0.5,bad],
    Units = [second,millisecond,microsecond,nanosecond,1000,seconds,0,bad],
    Dated = [{F,[D]} || D <- Dates ++ [bad,{1,2}],
             F <- [date_to_gregorian_days,day_of_the_week,valid_date,iso_week_number]]
         ++ [{F,[Y,M,D]} || {Y,M,D} <- Dates, F <- [date_to_gregorian_days,day_of_the_week,valid_date]]
         ++ [{last_day_of_the_month,[Y,M]} || {Y,M} <- [{-400,2},{-100,2},{0,2},{2000,2},
              {1900,2},{1,4},{1,12},{1,13},{1,0},{1,1.0},{bad,1}]]
         ++ [{is_leap_year,[Y]} || Y <- [-400,-100,-4,-1,0,1900,2000,Huge,bad,2020.0]]
         ++ [{gregorian_days_to_date,[D]} || D <- [-Huge,-146098,-146097,-146096,-366,-1,
              0,1,58,59,60,61,365,366,146096,146097,146098,719528,Huge,bad,0.25]],
    Timed = [{F,[S]} || S <- Seconds,
              F <- [seconds_to_time,seconds_to_daystime,gregorian_seconds_to_datetime]]
         ++ [{time_to_seconds,[T]} || T <- [{0,0,0},{23,59,59},{24,0,0},{0,60,0},
              {0,0,60},{0,0,-1},{0,1.0,0},bad]]
         ++ [{F,[D]} || D <- DateTimes, F <- [datetime_to_gregorian_seconds,universal_time_to_system_time]]
         ++ [{time_difference,[A,B]} || {A,B} <- [{Prior,Epoch},{Epoch,Prior},{Epoch,Epoch},
              {bad,Epoch},{Epoch,{{2020,1,0},{1,2,3}}}]]
         ++ [{F,[Now]} || F <- [now_to_datetime,now_to_universal_time],
              Now <- [{0,0,0},{-1,999999,42},{Huge,1,ignore},{1,2,bad},{bad,1,2},{1,2.5,0},bad]]
         ++ [{system_time_to_universal_time,[T,U]} || U <- Units, T <- [-1,0,Huge]]
         ++ [{universal_time_to_system_time,[Prior,[{unit,U}]]} || U <- Units]
         ++ [{F,[bad]} || F <- [local_time_to_universal_time,local_time_to_universal_time_dst,
              universal_time_to_local_time,local_time_to_system_time,now_to_local_time]]
         ++ [{local_time_to_universal_time,[Epoch,bad]},{local_time_to_system_time,[bad,[]]},
             {system_time_to_local_time,[0,bad]}],
    [{calendar,F,A} || {F,A} <- Dated ++ Timed ++ calendar_rfc_cases()].

calendar_rfc_cases() ->
    Ms = [{unit,millisecond}],
    Z = [{offset,"Z"}],
    Strings = ["1970-01-01T00:00:00Z","1970-01-01 00:00:00-00",
               "1970-01-01Q00:00:00.0005z","1970-01-01t00:00:00.999999Z",
               "1969-12-31T23:59:59.007Z","1970-01-01T23:59:60.55+02:00",
               "0000-02-29T00:00:00Z","-0004-02-29T12:30:45Z","-9999-01-01T00:00:00Z",
               "-9999-01-01T00:00:00+00:01","9999-12-31T23:59:59Z","9999-12-31T23:59:60Z",
               "2024-01-02T12:30:45+23:59","2024-01-02T12:30:45+24:00",
               "2024-01-02T12:30:45-00:60","2024-01-02T12:30:45-01:2",
               "2024-01-02T12:30:45","2024-01-02T12:30:45X01","2024-01-02T12:30:45.4.5Z",
               "2024-01-02T12:30:45+xx","2024-01-02T24:00:00Z","2024-01-02T12:30:60Z",
               "2024-01-00T12:30:45Z","2024-13-01T12:30:45Z","2024-01-02T12:3x:45Z",
               "+024-01-02T12:30:45Z","-+024-01-02T12:30:45Z","bad"],
    [{rfc3339_to_system_time,[S,Ms]} || V <- Strings, S <- [V,list_to_binary(V)]]
    ++ [{rfc3339_to_system_time,[V]} || V <- Strings ++ [bad,<<1:1>>,[],[0|bad]]]
    ++ [{rfc3339_to_system_time,["1970-01-01T00:00:00.54321Z",Options]} ||
          Options <- [[{unit,U}] || U <- [second,microsecond,nanosecond,1000,bad]] ++ [bad,[unit]]]
    ++ [{system_time_to_rfc3339,[T,[{unit,U}|Z]]} ||
          U <- [second,millisecond,microsecond,nanosecond],
          T <- [-377705116801,-377705116800,-1250,-1000,-1,0,1,253402300799,253402300800]]
    ++ [{system_time_to_rfc3339,[0,Options]} ||
          Options <- [[{offset,V}] || V <- [0,30,-30,150,-150,86400,"+02","-02:20","z",
                                         "+24:00","-00:60","++0:+0",bad,<<"Z">>]]
                   ++ [[{unit,native}|Z],[{unit,1000}|Z],[{unit,bad}|Z],[unit|Z],
                       [{time_designator,32},{return,binary}|Z],[{time_designator,300},{return,binary}|Z],
                       [{time_designator,foo}|Z],[{return,bad}|Z],[{offset,"Z"},{offset,"-01"}],bad]]
    ++ [{system_time_to_rfc3339,[bad]},{system_time_to_rfc3339,[0.25,Z]},
        {system_time_to_rfc3339,[0,[{offset,"Z"}|bad]]}].

%% These rows are captured afresh on a host with the same local zone for both VMs.
calendar_local_cases() ->
    Local = [{{Y,M,1},{12,34,56}} || Y <- [1902,1970,2003,2013,2024,3000], M <- [1,7]]
        ++ [{{2003,3,30},{2,30,0}},{{2003,10,26},{2,30,0}},
            {{9999,12,31},{23,59,59}},{{10000,1,1},{0,0,0}},{{30000,1,1},{0,0,0}}],
    [{calendar,F,[D]} || D <- Local, F <- [local_time_to_universal_time,
        local_time_to_universal_time_dst,local_time_to_system_time,universal_time_to_local_time]]
    ++ [{calendar,local_time_to_universal_time,[D,I]} || D <- Local, I <- [true,false,undefined]]
    ++ [{calendar,local_time_to_system_time,[D,[{unit,microsecond}]]} || D <- Local]
    ++ [{calendar,system_time_to_local_time,[T,second]} || T <- [-1,0,1,1234567890]]
    ++ [{calendar,system_time_to_rfc3339,[T]} || T <- [-1,0,1,1234567890]]
    ++ [{calendar,now_to_local_time,[{0,0,0}]}]
    ++ [{calendar,rfc3339_to_system_time,["2001-01-01T01:02:03.111Z",[{unit,native}]]}]
    ++ [{calendar,system_time_to_rfc3339,[T,[{unit,native},{offset,0}]]} || T <- [-1,0,1234567890]].
