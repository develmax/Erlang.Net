{module, record_cycles}.  %% version = 0

{exports, [{escape,2},
           {expose,0},
           {module_info,0},
           {module_info,1},
           {route,2},
           {run,2},
           {unsafe,2}]}.

{attributes, []}.

{labels, 42}.


{function, run, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2338/record_cycles.erl",4}]}.
    {func_info,{atom,record_cycles},{atom,run},2}.
  {label,2}.
    {test_heap,4,2}.
    {put_tuple2,{x,0},{list,[{atom,cell},{x,0},{atom,undefined}]}}.
    {call_only,2,{f,4}}. % walk/2


{function, walk, 2, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2338/record_cycles.erl",5}]}.
    {func_info,{atom,record_cycles},{atom,walk},2}.
  {label,4}.
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,3,true,
                                   #{1 => {t_atom,[cell]},
                                     3 => {t_atom,[undefined]}}}}]}}.
    {test,is_eq_exact,{f,5},[{x,1},{integer,0}]}.
    {call_only,1,{f,7}}. % finish/1
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2338/record_cycles.erl",6}]}.
    {gc_bif,'-',{f,0},2,[{x,1},{integer,1}],{x,1}}.
    {call_only,2,{f,4}}. % walk/2


{function, finish, 1, 7}.
  {label,6}.
    {line,[{location,"artifacts/beam-local/part-2338/record_cycles.erl",7}]}.
    {func_info,{atom,record_cycles},{atom,finish},1}.
  {label,7}.
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,3,true,
                                   #{1 => {t_atom,[cell]},
                                     3 => {t_atom,[undefined]}}}}]}}.
    {test_heap,3,1}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {put_tuple2,{x,0},{list,[{atom,ok},{x,0}]}}.
    return.


{function, route, 2, 9}.
  {label,8}.
    {line,[{location,"artifacts/beam-local/part-2338/record_cycles.erl",8}]}.
    {func_info,{atom,record_cycles},{atom,route},2}.
  {label,9}.
    {allocate_heap,0,4,2}.
    {put_tuple2,{x,0},{list,[{atom,cell},{x,0},{atom,undefined}]}}.
    {call,2,{f,11}}. % recover/2
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,3,true,
                                   #{1 => {t_atom,[cell]},
                                     3 => {t_atom,[undefined]}}}}]}}.
    {call_last,1,{f,16},0}. % read_result/1


{function, recover, 2, 11}.
  {label,10}.
    {line,[{location,"artifacts/beam-local/part-2338/record_cycles.erl",9}]}.
    {func_info,{atom,record_cycles},{atom,recover},2}.
  {label,11}.
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,3,true,
                                   #{1 => {t_atom,[cell]},
                                     3 => {t_atom,[undefined]}}}}]}}.
    {allocate,2,2}.
    {move,{x,0},{y,0}}.
    {'try',{y,1},{f,12}}.
    {test,is_eq_exact,{f,14},[{x,1},{atom,true}]}.
    {try_end,{y,1}}.
    {move,{literal,{cell,changed,undefined}},{x,0}}.
    {deallocate,2}.
    return.
  {label,12}.
    {try_case,{y,1}}.
    {test,is_eq_exact,
          {f,13},
          [{tr,{x,0},{t_atom,[error,exit,throw]}},{atom,error}]}.
    {move,{y,0},{x,0}}.
    {deallocate,2}.
    return.
  {label,13}.
    {bif,raise,{f,0},[{x,2},{x,1}],{x,0}}.
  {label,14}.
    {line,[{scope,[2]},
           {location,"artifacts/beam-local/part-2338/record_cycles.erl",11}]}.
    {badmatch,{x,1}}.


{function, read_result, 1, 16}.
  {label,15}.
    {line,[{location,"artifacts/beam-local/part-2338/record_cycles.erl",15}]}.
    {func_info,{atom,record_cycles},{atom,read_result},1}.
  {label,16}.
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,3,true,
                                   #{1 => {t_atom,[cell]},
                                     3 => {t_atom,[undefined]}}}}]}}.
    {test_heap,3,1}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {put_tuple2,{x,0},{list,[{atom,seen},{x,0}]}}.
    return.


{function, unsafe, 2, 18}.
  {label,17}.
    {line,[{location,"artifacts/beam-local/part-2338/record_cycles.erl",16}]}.
    {func_info,{atom,record_cycles},{atom,unsafe},2}.
  {label,18}.
    {test_heap,4,2}.
    {put_tuple2,{x,0},{list,[{atom,cell},{x,0},{atom,undefined}]}}.
    {call_only,2,{f,20}}. % mixed/2


{function, mixed, 2, 20}.
  {label,19}.
    {line,[{location,"artifacts/beam-local/part-2338/record_cycles.erl",17}]}.
    {func_info,{atom,record_cycles},{atom,mixed},2}.
  {label,20}.
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_union,none,none,none,
                     [{{3,{t_atom,[cell]}},
                       {t_tuple,3,true,
                           #{1 => {t_atom,[cell]},3 => {t_atom,[undefined]}}}},
                      {{3,{t_atom,[other]}},
                       {t_tuple,3,true,
                           #{1 => {t_atom,[other]},
                             2 => {t_atom,[wrong]},
                             3 => nil}}}],
                     none,none}}]}}.
    {select_val,{x,1},{f,23},{list,[{integer,0},{f,22},{integer,1},{f,21}]}}.
  {label,21}.
    {move,{integer,0},{x,1}}.
    {move,{literal,{other,wrong,[]}},{x,0}}.
    {call_only,2,{f,20}}. % mixed/2
  {label,22}.
    {call_only,1,{f,25}}. % check/1
  {label,23}.
    {line,[{location,"artifacts/beam-local/part-2338/record_cycles.erl",19}]}.
    {gc_bif,'-',{f,0},2,[{x,1},{integer,1}],{x,1}}.
    {call_only,2,{f,20}}. % mixed/2


{function, check, 1, 25}.
  {label,24}.
    {line,[{location,"artifacts/beam-local/part-2338/record_cycles.erl",20}]}.
    {func_info,{atom,record_cycles},{atom,check},1}.
  {label,25}.
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_union,none,none,none,
                     [{{3,{t_atom,[cell]}},
                       {t_tuple,3,true,
                           #{1 => {t_atom,[cell]},3 => {t_atom,[undefined]}}}},
                      {{3,{t_atom,[other]}},
                       {t_tuple,3,true,
                           #{1 => {t_atom,[other]},
                             2 => {t_atom,[wrong]},
                             3 => nil}}}],
                     none,none}}]}}.
    {test,is_tagged_tuple,
          {f,26},
          [{tr,{x,0},
               {t_union,none,none,none,
                        [{{3,{t_atom,[cell]}},
                          {t_tuple,3,true,
                                   #{1 => {t_atom,[cell]},
                                     3 => {t_atom,[undefined]}}}},
                         {{3,{t_atom,[other]}},
                          {t_tuple,3,true,
                                   #{1 => {t_atom,[other]},
                                     2 => {t_atom,[wrong]},
                                     3 => nil}}}],
                        none,none}},
           3,
           {atom,cell}]}.
    {test_heap,3,1}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {put_tuple2,{x,0},{list,[{atom,ok},{x,0}]}}.
    return.
  {label,26}.
    {move,{literal,{other,wrong,[]}},{x,0}}.
    {jump,{f,24}}.


{function, expose, 0, 28}.
  {label,27}.
    {line,[{location,"artifacts/beam-local/part-2338/record_cycles.erl",21}]}.
    {func_info,{atom,record_cycles},{atom,expose},0}.
  {label,28}.
    {test_heap,{alloc,[{words,0},{floats,0},{funs,1}]},0}.
    {make_fun3,{f,37},0,0,{x,0},{list,[]}}.
    {'%',{var_info,{x,0},
                   [{fun_type,{t_tuple,2,true,#{1 => {t_atom,[open]}}}}]}}.
    return.


{function, escape, 2, 30}.
  {label,29}.
    {line,[{location,"artifacts/beam-local/part-2338/record_cycles.erl",22}]}.
    {func_info,{atom,record_cycles},{atom,escape},2}.
  {label,30}.
    {allocate_heap,0,4,2}.
    {put_tuple2,{x,0},{list,[{atom,cell},{x,0},{atom,undefined}]}}.
    {call,2,{f,32}}. % bad_return/2
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_union,none,none,none,
                     [{{3,{t_atom,[cell]}},
                       {t_tuple,3,true,
                           #{1 => {t_atom,[cell]},3 => {t_atom,[undefined]}}}},
                      {{3,{t_atom,[other]}},
                       {t_tuple,3,true,
                           #{1 => {t_atom,[other]},
                             2 => {t_atom,[bad]},
                             3 => nil}}}],
                     none,none}}]}}.
    {call_last,1,{f,37},0}. % finish_open/1


{function, bad_return, 2, 32}.
  {label,31}.
    {line,[{location,"artifacts/beam-local/part-2338/record_cycles.erl",23}]}.
    {func_info,{atom,record_cycles},{atom,bad_return},2}.
  {label,32}.
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,3,true,
                                   #{1 => {t_atom,[cell]},
                                     3 => {t_atom,[undefined]}}}}]}}.
    {allocate,1,2}.
    {'try',{y,0},{f,33}}.
    {test,is_eq_exact,{f,35},[{x,1},{atom,true}]}.
    {try_end,{y,0}}.
    {deallocate,1}.
    return.
  {label,33}.
    {try_case,{y,0}}.
    {test,is_eq_exact,
          {f,34},
          [{tr,{x,0},{t_atom,[error,exit,throw]}},{atom,error}]}.
    {move,{literal,{other,bad,[]}},{x,0}}.
    {deallocate,1}.
    return.
  {label,34}.
    {bif,raise,{f,0},[{x,2},{x,1}],{x,0}}.
  {label,35}.
    {line,[{scope,[2]},
           {location,"artifacts/beam-local/part-2338/record_cycles.erl",24}]}.
    {badmatch,{x,1}}.


{function, finish_open, 1, 37}.
  {label,36}.
    {line,[{location,"artifacts/beam-local/part-2338/record_cycles.erl",27}]}.
    {func_info,{atom,record_cycles},{atom,finish_open},1}.
  {label,37}.
    {test,is_tagged_tuple,{f,36},[{x,0},3,{atom,cell}]}.
    {test_heap,3,1}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {put_tuple2,{x,0},{list,[{atom,open},{x,0}]}}.
    return.


{function, module_info, 0, 39}.
  {label,38}.
    {line,[]}.
    {func_info,{atom,record_cycles},{atom,module_info},0}.
  {label,39}.
    {move,{atom,record_cycles},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 41}.
  {label,40}.
    {line,[]}.
    {func_info,{atom,record_cycles},{atom,module_info},1}.
  {label,41}.
    {move,{x,0},{x,1}}.
    {move,{atom,record_cycles},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
