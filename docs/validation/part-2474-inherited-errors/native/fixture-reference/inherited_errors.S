{module, inherited_errors}.  %% version = 0

{exports, [{module_info,0},
           {module_info,1},
           {one,1},
           {prefix,3},
           {run,3},
           {select,4},
           {test,4}]}.

{attributes, []}.

{labels, 57}.


{function, test, 4, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2474/next-probe/inherited_errors.erl",
                     4}]}.
    {func_info,{atom,inherited_errors},{atom,test},4}.
  {label,2}.
    {test_heap,5,4}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1},{x,2},{x,3}]}}.
    return.


{function, run, 3, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2474/next-probe/inherited_errors.erl",
                     5}]}.
    {func_info,{atom,inherited_errors},{atom,run},3}.
  {label,4}.
    {allocate,4,3}.
    {move,{x,2},{y,0}}.
    {move,{x,1},{y,1}}.
    {move,{x,0},{y,2}}.
    {'try',{y,3},{f,5}}.
    {line,[{location,"artifacts/beam-local/part-2474/next-probe/inherited_errors.erl",
                     6}]}.
    {call_ext,3,{extfunc,lists,sublist,3}}.
    {try_end,{y,3}}.
    {deallocate,4}.
    return.
  {label,5}.
    {try_case,{y,3}}.
    {move,{x,1},{y,3}}.
    {test,is_eq_exact,
          {f,11},
          [{tr,{x,0},{t_atom,[error,exit,throw]}},{atom,error}]}.
    {test_heap,6,3}.
    {put_list,{y,0},nil,{x,0}}.
    {put_list,{y,1},{x,0},{x,0}}.
    {put_list,{y,2},{x,0},{y,2}}.
    {move,{x,2},{x,0}}.
    build_stacktrace.
    {test,is_nonempty_list,{f,10},[{x,0}]}.
    {get_hd,{x,0},{x,1}}.
    {test,is_tuple,{f,10},[{x,1}]}.
    {test,test_arity,{f,10},[{x,1},4]}.
    {test,is_tagged_tuple,{f,6},[{y,3},2,{atom,case_clause}]}.
    {move,{atom,invalid},{y,3}}.
  {label,6}.
    {get_tuple_element,{x,1},3,{x,2}}.
    {move,{integer,1},{x,1}}.
    {init_yregs,{list,[{y,0},{y,1}]}}.
    {move,{atom,error_info},{x,0}}.
    {line,[{scope,[0]},
           {location,"artifacts/beam-local/part-2474/next-probe/inherited_errors.erl",
                     34}]}.
    {call_ext,3,{extfunc,lists,keyfind,3}}.
    {test,is_tuple,
          {f,7},
          [{tr,{x,0},
               {t_union,{t_atom,[false]},
                        none,none,
                        {t_tuple,1,false,#{1 => {t_atom,[error_info]}}},
                        none,none}}]}.
    {test,is_tagged_tuple,
          {f,12},
          [{tr,{x,0},{t_tuple,1,false,#{1 => {t_atom,[error_info]}}}},
           2,
           {atom,error_info}]}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {jump,{f,8}}.
  {label,7}.
    {move,{literal,#{}},{x,0}}.
  {label,8}.
    {test,is_map,{f,9},[{x,0}]}.
    {put_map_assoc,{f,0},
                   {x,0},
                   {x,0},
                   1,
                   {list,[{atom,module},{atom,demo_error}]}}.
    {test_heap,5,1}.
    {put_tuple2,{x,0},{list,[{atom,error_info},{x,0}]}}.
    {put_list,{x,0},nil,{x,2}}.
    {move,{y,2},{x,1}}.
    {move,{y,3},{x,0}}.
    {line,[{scope,[0]},
           {location,"artifacts/beam-local/part-2474/next-probe/inherited_errors.erl",
                     38}]}.
    {call_ext_last,3,{extfunc,erlang,error,3},4}.
  {label,9}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,badmap},{x,0}]}}.
    {call_ext_last,1,{extfunc,erlang,error,1},4}.
  {label,10}.
    {move,{y,2},{x,1}}.
    {move,{x,0},{x,2}}.
    {move,{y,3},{x,0}}.
    {call_last,3,{f,56},4}. % '-inlined-relay/3-'/3
  {label,11}.
    {bif,raise,{f,0},[{x,2},{x,1}],{x,0}}.
  {label,12}.
    {line,[{scope,[0]},
           {location,"artifacts/beam-local/part-2474/next-probe/inherited_errors.erl",
                     34}]}.
    {case_end,{x,0}}.


{function, one, 1, 14}.
  {label,13}.
    {line,[{location,"artifacts/beam-local/part-2474/next-probe/inherited_errors.erl",
                     9}]}.
    {func_info,{atom,inherited_errors},{atom,one},1}.
  {label,14}.
    {allocate,2,1}.
    {move,{x,0},{y,0}}.
    {'try',{y,1},{f,15}}.
    {line,[{location,"artifacts/beam-local/part-2474/next-probe/inherited_errors.erl",
                     10}]}.
    {call_ext,1,{extfunc,lists,last,1}}.
    {try_end,{y,1}}.
    {deallocate,2}.
    return.
  {label,15}.
    {try_case,{y,1}}.
    {move,{x,1},{y,1}}.
    {test,is_eq_exact,
          {f,21},
          [{tr,{x,0},{t_atom,[error,exit,throw]}},{atom,error}]}.
    {test_heap,2,3}.
    {put_list,{y,0},nil,{y,0}}.
    {move,{x,2},{x,0}}.
    build_stacktrace.
    {test,is_nonempty_list,{f,20},[{x,0}]}.
    {get_hd,{x,0},{x,1}}.
    {test,is_tuple,{f,20},[{x,1}]}.
    {test,test_arity,{f,20},[{x,1},4]}.
    {test,is_tagged_tuple,{f,16},[{y,1},2,{atom,case_clause}]}.
    {move,{atom,invalid},{y,1}}.
  {label,16}.
    {get_tuple_element,{x,1},3,{x,2}}.
    {move,{integer,1},{x,1}}.
    {move,{atom,error_info},{x,0}}.
    {line,[{scope,[0]},
           {location,"artifacts/beam-local/part-2474/next-probe/inherited_errors.erl",
                     34}]}.
    {call_ext,3,{extfunc,lists,keyfind,3}}.
    {test,is_tuple,
          {f,17},
          [{tr,{x,0},
               {t_union,{t_atom,[false]},
                        none,none,
                        {t_tuple,1,false,#{1 => {t_atom,[error_info]}}},
                        none,none}}]}.
    {test,is_tagged_tuple,
          {f,22},
          [{tr,{x,0},{t_tuple,1,false,#{1 => {t_atom,[error_info]}}}},
           2,
           {atom,error_info}]}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {jump,{f,18}}.
  {label,17}.
    {move,{literal,#{}},{x,0}}.
  {label,18}.
    {test,is_map,{f,19},[{x,0}]}.
    {put_map_assoc,{f,0},
                   {x,0},
                   {x,0},
                   1,
                   {list,[{atom,module},{atom,demo_error}]}}.
    {test_heap,5,1}.
    {put_tuple2,{x,0},{list,[{atom,error_info},{x,0}]}}.
    {put_list,{x,0},nil,{x,2}}.
    {move,{y,0},{x,1}}.
    {move,{y,1},{x,0}}.
    {line,[{scope,[0]},
           {location,"artifacts/beam-local/part-2474/next-probe/inherited_errors.erl",
                     38}]}.
    {call_ext_last,3,{extfunc,erlang,error,3},2}.
  {label,19}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,badmap},{x,0}]}}.
    {call_ext_last,1,{extfunc,erlang,error,1},2}.
  {label,20}.
    {move,{y,0},{x,1}}.
    {move,{x,0},{x,2}}.
    {move,{y,1},{x,0}}.
    {call_last,3,{f,56},2}. % '-inlined-relay/3-'/3
  {label,21}.
    {bif,raise,{f,0},[{x,2},{x,1}],{x,0}}.
  {label,22}.
    {line,[{scope,[0]},
           {location,"artifacts/beam-local/part-2474/next-probe/inherited_errors.erl",
                     34}]}.
    {case_end,{x,0}}.


{function, prefix, 3, 24}.
  {label,23}.
    {line,[{location,"artifacts/beam-local/part-2474/next-probe/inherited_errors.erl",
                     13}]}.
    {func_info,{atom,inherited_errors},{atom,prefix},3}.
  {label,24}.
    {allocate,4,3}.
    {init_yregs,{list,[{y,3}]}}.
    {move,{x,2},{y,0}}.
    {move,{x,1},{y,1}}.
    {move,{x,0},{y,2}}.
    {move,{x,2},{x,1}}.
    {move,{atom,marker},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2474/next-probe/inherited_errors.erl",
                     14}]}.
    {call,2,{f,50}}. % before_call/2
    {'try',{y,3},{f,25}}.
    {move,{y,0},{x,2}}.
    {move,{y,1},{x,1}}.
    {move,{y,2},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2474/next-probe/inherited_errors.erl",
                     15}]}.
    {call_ext,3,{extfunc,lists,sublist,3}}.
    {try_end,{y,3}}.
    {deallocate,4}.
    return.
  {label,25}.
    {try_case,{y,3}}.
    {move,{x,1},{y,3}}.
    {test,is_eq_exact,
          {f,31},
          [{tr,{x,0},{t_atom,[error,exit,throw]}},{atom,error}]}.
    {test_heap,6,3}.
    {put_list,{y,0},nil,{x,0}}.
    {put_list,{y,1},{x,0},{x,0}}.
    {put_list,{y,2},{x,0},{y,2}}.
    {move,{x,2},{x,0}}.
    build_stacktrace.
    {test,is_nonempty_list,{f,30},[{x,0}]}.
    {get_hd,{x,0},{x,1}}.
    {test,is_tuple,{f,30},[{x,1}]}.
    {test,test_arity,{f,30},[{x,1},4]}.
    {test,is_tagged_tuple,{f,26},[{y,3},2,{atom,case_clause}]}.
    {move,{atom,invalid},{y,3}}.
  {label,26}.
    {get_tuple_element,{x,1},3,{x,2}}.
    {move,{integer,1},{x,1}}.
    {init_yregs,{list,[{y,0},{y,1}]}}.
    {move,{atom,error_info},{x,0}}.
    {line,[{scope,[0]},
           {location,"artifacts/beam-local/part-2474/next-probe/inherited_errors.erl",
                     34}]}.
    {call_ext,3,{extfunc,lists,keyfind,3}}.
    {test,is_tuple,
          {f,27},
          [{tr,{x,0},
               {t_union,{t_atom,[false]},
                        none,none,
                        {t_tuple,1,false,#{1 => {t_atom,[error_info]}}},
                        none,none}}]}.
    {test,is_tagged_tuple,
          {f,32},
          [{tr,{x,0},{t_tuple,1,false,#{1 => {t_atom,[error_info]}}}},
           2,
           {atom,error_info}]}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {jump,{f,28}}.
  {label,27}.
    {move,{literal,#{}},{x,0}}.
  {label,28}.
    {test,is_map,{f,29},[{x,0}]}.
    {put_map_assoc,{f,0},
                   {x,0},
                   {x,0},
                   1,
                   {list,[{atom,module},{atom,demo_error}]}}.
    {test_heap,5,1}.
    {put_tuple2,{x,0},{list,[{atom,error_info},{x,0}]}}.
    {put_list,{x,0},nil,{x,2}}.
    {move,{y,2},{x,1}}.
    {move,{y,3},{x,0}}.
    {line,[{scope,[0]},
           {location,"artifacts/beam-local/part-2474/next-probe/inherited_errors.erl",
                     38}]}.
    {call_ext_last,3,{extfunc,erlang,error,3},4}.
  {label,29}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,badmap},{x,0}]}}.
    {call_ext_last,1,{extfunc,erlang,error,1},4}.
  {label,30}.
    {move,{y,2},{x,1}}.
    {move,{x,0},{x,2}}.
    {move,{y,3},{x,0}}.
    {call_last,3,{f,56},4}. % '-inlined-relay/3-'/3
  {label,31}.
    {bif,raise,{f,0},[{x,2},{x,1}],{x,0}}.
  {label,32}.
    {line,[{scope,[0]},
           {location,"artifacts/beam-local/part-2474/next-probe/inherited_errors.erl",
                     34}]}.
    {case_end,{x,0}}.


{function, select, 4, 34}.
  {label,33}.
    {line,[{location,"artifacts/beam-local/part-2474/next-probe/inherited_errors.erl",
                     18}]}.
    {func_info,{atom,inherited_errors},{atom,select},4}.
  {label,34}.
    {allocate,5,4}.
    {init_yregs,{list,[{y,4}]}}.
    {move,{x,3},{y,0}}.
    {move,{x,2},{y,1}}.
    {move,{x,1},{y,2}}.
    {move,{x,0},{y,3}}.
    {move,{x,3},{x,1}}.
    {move,{atom,marker},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2474/next-probe/inherited_errors.erl",
                     19}]}.
    {call,2,{f,50}}. % before_call/2
    {'try',{y,4},{f,40}}.
    {test,is_pid,{f,35},[{y,2}]}.
    {move,{y,2},{x,1}}.
    {jump,{f,39}}.
  {label,35}.
    {select_val,{y,2},
                {f,47},
                {list,[{atom,finish},
                       {f,38},
                       {atom,left},
                       {f,37},
                       {atom,right},
                       {f,36},
                       {atom,start},
                       {f,38}]}}.
  {label,36}.
    {move,{atom,finish},{x,1}}.
    {jump,{f,39}}.
  {label,37}.
    {move,{atom,start},{x,1}}.
    {jump,{f,39}}.
  {label,38}.
    {move,{y,2},{x,1}}.
  {label,39}.
    {move,{y,0},{x,3}}.
    {move,{y,1},{x,2}}.
    {move,{y,3},{x,0}}.
    {line,[{scope,[2]},
           {location,"artifacts/beam-local/part-2474/next-probe/inherited_errors.erl",
                     28}]}.
    {call_ext,4,{extfunc,inherited_errors,test,4}}.
    {try_end,{y,4}}.
    {deallocate,5}.
    return.
  {label,40}.
    {try_case,{y,4}}.
    {move,{x,1},{y,4}}.
    {test,is_eq_exact,
          {f,46},
          [{tr,{x,0},{t_atom,[error,exit,throw]}},{atom,error}]}.
    {test_heap,8,3}.
    {put_list,{y,0},nil,{x,0}}.
    {put_list,{y,1},{x,0},{x,0}}.
    {put_list,{y,2},{x,0},{x,0}}.
    {put_list,{y,3},{x,0},{y,3}}.
    {move,{x,2},{x,0}}.
    build_stacktrace.
    {test,is_nonempty_list,{f,45},[{x,0}]}.
    {get_hd,{x,0},{x,1}}.
    {test,is_tuple,{f,45},[{x,1}]}.
    {test,test_arity,{f,45},[{x,1},4]}.
    {test,is_tagged_tuple,{f,41},[{y,4},2,{atom,case_clause}]}.
    {move,{atom,invalid},{y,4}}.
  {label,41}.
    {get_tuple_element,{x,1},3,{x,2}}.
    {move,{integer,1},{x,1}}.
    {init_yregs,{list,[{y,0},{y,1},{y,2}]}}.
    {move,{atom,error_info},{x,0}}.
    {line,[{scope,[0]},
           {location,"artifacts/beam-local/part-2474/next-probe/inherited_errors.erl",
                     34}]}.
    {call_ext,3,{extfunc,lists,keyfind,3}}.
    {test,is_tuple,
          {f,42},
          [{tr,{x,0},
               {t_union,{t_atom,[false]},
                        none,none,
                        {t_tuple,1,false,#{1 => {t_atom,[error_info]}}},
                        none,none}}]}.
    {test,is_tagged_tuple,
          {f,48},
          [{tr,{x,0},{t_tuple,1,false,#{1 => {t_atom,[error_info]}}}},
           2,
           {atom,error_info}]}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {jump,{f,43}}.
  {label,42}.
    {move,{literal,#{}},{x,0}}.
  {label,43}.
    {test,is_map,{f,44},[{x,0}]}.
    {put_map_assoc,{f,0},
                   {x,0},
                   {x,0},
                   1,
                   {list,[{atom,module},{atom,demo_error}]}}.
    {test_heap,5,1}.
    {put_tuple2,{x,0},{list,[{atom,error_info},{x,0}]}}.
    {put_list,{x,0},nil,{x,2}}.
    {move,{y,3},{x,1}}.
    {move,{y,4},{x,0}}.
    {line,[{scope,[0]},
           {location,"artifacts/beam-local/part-2474/next-probe/inherited_errors.erl",
                     38}]}.
    {call_ext_last,3,{extfunc,erlang,error,3},5}.
  {label,44}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,badmap},{x,0}]}}.
    {call_ext_last,1,{extfunc,erlang,error,1},5}.
  {label,45}.
    {move,{y,3},{x,1}}.
    {move,{x,0},{x,2}}.
    {move,{y,4},{x,0}}.
    {call_last,3,{f,56},5}. % '-inlined-relay/3-'/3
  {label,46}.
    {bif,raise,{f,0},[{x,2},{x,1}],{x,0}}.
  {label,47}.
    {line,[{scope,[2]},
           {location,"artifacts/beam-local/part-2474/next-probe/inherited_errors.erl",
                     21}]}.
    {case_end,{y,2}}.
  {label,48}.
    {line,[{scope,[0]},
           {location,"artifacts/beam-local/part-2474/next-probe/inherited_errors.erl",
                     34}]}.
    {case_end,{x,0}}.


{function, before_call, 2, 50}.
  {label,49}.
    {line,[{location,"artifacts/beam-local/part-2474/next-probe/inherited_errors.erl",
                     31}]}.
    {func_info,{atom,inherited_errors},{atom,before_call},2}.
  {label,50}.
    {'%',{var_info,{x,0},[{type,{t_atom,[marker]}}]}}.
    {call_ext_only,2,{extfunc,erlang,put,2}}.


{function, module_info, 0, 52}.
  {label,51}.
    {line,[]}.
    {func_info,{atom,inherited_errors},{atom,module_info},0}.
  {label,52}.
    {move,{atom,inherited_errors},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 54}.
  {label,53}.
    {line,[]}.
    {func_info,{atom,inherited_errors},{atom,module_info},1}.
  {label,54}.
    {move,{x,0},{x,1}}.
    {move,{atom,inherited_errors},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-inlined-relay/3-', 3, 56}.
  {label,55}.
    {line,[{location,"artifacts/beam-local/part-2474/next-probe/inherited_errors.erl",
                     32}]}.
    {func_info,{atom,inherited_errors},{atom,'-inlined-relay/3-'},3}.
  {label,56}.
    {jump,{f,55}}.
