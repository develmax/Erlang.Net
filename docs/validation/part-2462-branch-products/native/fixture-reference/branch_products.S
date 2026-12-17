{module, branch_products}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{run,3}]}.

{attributes, []}.

{labels, 47}.


{function, run, 3, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2462/next-probe-two/branch_products.erl",
                     4}]}.
    {func_info,{atom,branch_products},{atom,run},3}.
  {label,2}.
    {test,is_tuple,{f,1},[{x,0}]}.
    {select_tuple_arity,{tr,{x,0},{t_tuple,0,false,#{}}},
                        {f,1},
                        {list,[2,{f,23},4,{f,3}]}}.
  {label,3}.
    {get_tuple_element,{x,0},0,{x,3}}.
    {get_tuple_element,{x,0},1,{x,4}}.
    {get_tuple_element,{x,0},2,{x,5}}.
    {get_tuple_element,{x,0},3,{x,6}}.
    {select_val,{x,3},
                {f,1},
                {list,[{atom,bits},
                       {f,19},
                       {atom,full},
                       {f,18},
                       {atom,key},
                       {f,15},
                       {atom,many},
                       {f,14},
                       {atom,pair},
                       {f,13},
                       {atom,range},
                       {f,12},
                       {atom,request},
                       {f,4}]}}.
  {label,4}.
    {allocate,5,7}.
    {init_yregs,{list,[{y,0}]}}.
    {move,{x,5},{y,1}}.
    {move,{x,6},{y,2}}.
    {move,{x,2},{y,3}}.
    {move,{x,1},{y,4}}.
    {test,is_tagged_tuple,{f,5},[{x,5},4,{atom,key}]}.
    {get_tuple_element,{x,5},2,{x,0}}.
    {test,is_nil,{f,5},[{x,0}]}.
    {line,[{location,"artifacts/beam-local/part-2462/next-probe-two/branch_products.erl",
                     7}]}.
    {gc_bif,length,{f,0},7,[{x,6}],{x,1}}.
    {get_tuple_element,{x,5},3,{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2462/next-probe-two/branch_products.erl",
                     8}]}.
    {call,2,{f,29}}. % enabled/2
    {move,{x,0},{y,0}}.
    {jump,{f,6}}.
  {label,5}.
    {move,{atom,false},{y,0}}.
  {label,6}.
    {move,{y,3},{x,1}}.
    {move,{atom,false},{x,2}}.
    {move,{atom,allow},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2462/next-probe-two/branch_products.erl",
                     11}]}.
    {call_ext,3,{extfunc,proplists,get_value,3}}.
    {select_val,{y,0},{f,27},{list,[{atom,false},{f,10},{atom,true},{f,7}]}}.
  {label,7}.
    {select_val,{x,0},{f,27},{list,[{atom,false},{f,9},{atom,true},{f,8}]}}.
  {label,8}.
    {test,is_tagged_tuple,{f,25},[{y,1},4,{atom,key}]}.
    {test_heap,5,0}.
    {update_record,{atom,reuse},
                   4,
                   {tr,{y,1},{t_tuple,4,true,#{1 => {t_atom,[key]}}}},
                   {x,0},
                   {list,[3,{atom,forced}]}}.
    {move,{y,4},{x,1}}.
    {init_yregs,{list,[{y,0}]}}.
    {line,[{location,"artifacts/beam-local/part-2462/next-probe-two/branch_products.erl",
                     14}]}.
    {call,2,{f,31}}. % info/2
    {move,{x,0},{y,0}}.
    {test,is_tuple,{f,24},[{x,0}]}.
    {test,test_arity,{f,24},[{x,0},2]}.
    {test_heap,5,0}.
    {update_record,{atom,reuse},
                   4,
                   {tr,{y,1},{t_tuple,4,true,#{1 => {t_atom,[key]}}}},
                   {x,0},
                   {list,[3,{atom,forced}]}}.
    {move,{y,4},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2462/next-probe-two/branch_products.erl",
                     15}]}.
    {call,2,{f,34}}. % path/2
    {test_heap,15,1}.
    {get_tuple_element,{y,0},0,{x,1}}.
    {get_tuple_element,{y,0},1,{x,2}}.
    {put_tuple2,{x,0},{list,[{atom,path},{x,0}]}}.
    {put_list,{x,0},nil,{x,0}}.
    {put_tuple2,{x,2},{list,[{atom,text},{x,2}]}}.
    {put_list,{x,2},{x,0},{x,0}}.
    {put_tuple2,{x,1},{list,[{atom,tag},{x,1}]}}.
    {put_list,{x,1},{x,0},{x,0}}.
    {move,{x,0},{y,0}}.
    {jump,{f,11}}.
  {label,9}.
    {move,nil,{y,0}}.
    {jump,{f,11}}.
  {label,10}.
    {move,{y,4},{x,1}}.
    {init_yregs,{list,[{y,0}]}}.
    {move,{y,1},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2462/next-probe-two/branch_products.erl",
                     17}]}.
    {call,2,{f,31}}. % info/2
    {move,{x,0},{y,0}}.
    {test,is_tuple,{f,26},[{x,0}]}.
    {test,test_arity,{f,26},[{x,0},2]}.
    {move,{y,4},{x,1}}.
    {move,{y,1},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2462/next-probe-two/branch_products.erl",
                     18}]}.
    {call,2,{f,34}}. % path/2
    {test_heap,15,1}.
    {get_tuple_element,{y,0},0,{x,1}}.
    {get_tuple_element,{y,0},1,{x,2}}.
    {put_tuple2,{x,0},{list,[{atom,path},{x,0}]}}.
    {put_list,{x,0},nil,{x,0}}.
    {put_tuple2,{x,2},{list,[{atom,text},{x,2}]}}.
    {put_list,{x,2},{x,0},{x,0}}.
    {put_tuple2,{x,1},{list,[{atom,tag},{x,1}]}}.
    {put_list,{x,1},{x,0},{x,0}}.
    {move,{x,0},{y,0}}.
  {label,11}.
    {move,{y,3},{x,2}}.
    {move,{y,4},{x,1}}.
    {move,{y,1},{x,0}}.
    {move,{y,0},{y,1}}.
    {trim,1,4}.
    {line,[{location,"artifacts/beam-local/part-2462/next-probe-two/branch_products.erl",
                     20}]}.
    {call,3,{f,38}}. % wrap/3
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,2,true,#{1 => {t_atom,[wrapped]}}}}]}}.
    {test_heap,{alloc,[{words,0},{floats,0},{funs,1}]},1}.
    {make_fun3,{f,38},0,0,{x,1},{list,[]}}.
    {'%',{var_info,{x,1},
                   [{fun_type,{t_tuple,2,true,#{1 => {t_atom,[wrapped]}}}}]}}.
    {move,{y,1},{x,4}}.
    {move,{y,3},{x,2}}.
    {move,{x,0},{y,3}}.
    {move,{y,2},{x,3}}.
    {move,{x,1},{x,0}}.
    {move,{x,4},{x,1}}.
    {move,{y,0},{y,2}}.
    {trim,2,2}.
    {call,4,{f,36}}. % apply_many/4
    {'%',{var_info,{x,0},
                   [{type,{t_list,{t_tuple,2,true,#{1 => {t_atom,[wrapped]}}},
                                  nil}}]}}.
    {test_heap,6,1}.
    {put_list,{y,1},{x,0},{x,0}}.
    {put_tuple2,{x,0},{list,[{atom,entry},{y,0},{x,0}]}}.
    {deallocate,2}.
    return.
  {label,12}.
    {allocate,1,7}.
    {move,{x,6},{y,0}}.
    {move,{x,5},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2462/next-probe-two/branch_products.erl",
                     24}]}.
    {call_ext,1,{extfunc,erlang,integer_to_list,1}}.
    {swap,{y,0},{x,0}}.
    {call_ext,1,{extfunc,erlang,integer_to_list,1}}.
    {test_heap,4,1}.
    {put_list,{integer,46},{x,0},{x,0}}.
    {put_list,{integer,46},{x,0},{x,1}}.
    {move,{y,0},{x,0}}.
    {trim,1,0}.
    {call_ext,2,{extfunc,erlang,'++',2}}.
    {test_heap,9,1}.
    {put_tuple2,{x,0},{list,[{atom,v},{x,0}]}}.
    {put_list,{x,0},nil,{x,0}}.
    {put_tuple2,{x,0},{list,[{atom,r},{x,0},nil]}}.
    {deallocate,0}.
    return.
  {label,13}.
    {test,is_tagged_tuple,{f,1},[{x,5},4,{atom,key}]}.
    {allocate,3,7}.
    {move,{x,6},{y,0}}.
    {move,{x,2},{y,1}}.
    {move,{x,1},{y,2}}.
    {move,{x,5},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2462/next-probe-two/branch_products.erl",
                     29}]}.
    {call,3,{f,38}}. % wrap/3
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,2,true,#{1 => {t_atom,[wrapped]}}}}]}}.
    {move,{y,0},{x,3}}.
    {move,{y,2},{x,1}}.
    {move,{x,0},{y,2}}.
    {move,{y,1},{x,2}}.
    {trim,2,1}.
    {move,{x,3},{x,0}}.
    {call,3,{f,38}}. % wrap/3
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,2,true,#{1 => {t_atom,[wrapped]}}}}]}}.
    {test_heap,7,1}.
    {put_list,{x,0},nil,{x,0}}.
    {put_list,{y,0},{x,0},{x,0}}.
    {put_tuple2,{x,0},{list,[{atom,pair},{x,0}]}}.
    {deallocate,1}.
    return.
  {label,14}.
    {allocate_heap,3,{alloc,[{words,0},{floats,0},{funs,1}]},7}.
    {move,{x,6},{y,0}}.
    {move,{x,2},{y,1}}.
    {move,{x,1},{y,2}}.
    {make_fun3,{f,38},0,0,{x,0},{list,[]}}.
    {'%',{var_info,{x,0},
                   [{fun_type,{t_tuple,2,true,#{1 => {t_atom,[wrapped]}}}}]}}.
    {move,{x,2},{x,3}}.
    {move,{x,1},{x,2}}.
    {move,{x,5},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2462/next-probe-two/branch_products.erl",
                     30}]}.
    {call,4,{f,36}}. % apply_many/4
    {'%',{var_info,{x,0},
                   [{type,{t_list,{t_tuple,2,true,#{1 => {t_atom,[wrapped]}}},
                                  nil}}]}}.
    {move,{y,0},{x,3}}.
    {move,{y,2},{x,1}}.
    {move,{x,0},{y,2}}.
    {move,{y,1},{x,2}}.
    {trim,2,1}.
    {move,{x,3},{x,0}}.
    {call,3,{f,38}}. % wrap/3
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,2,true,#{1 => {t_atom,[wrapped]}}}}]}}.
    {test_heap,10,1}.
    {put_list,{x,0},nil,{x,0}}.
    {put_tuple2,{x,1},{list,[{atom,body},{y,0}]}}.
    {put_list,{x,1},{x,0},{x,0}}.
    {put_tuple2,{x,0},{list,[{atom,many},{x,0}]}}.
    {deallocate,1}.
    return.
  {label,15}.
    {test,is_nil,{f,16},[{x,5}]}.
    {allocate,0,7}.
    {move,{x,6},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2462/next-probe-two/branch_products.erl",
                     21}]}.
    {call_ext,1,{extfunc,erlang,atom_to_list,1}}.
    {test_heap,9,1}.
    {put_tuple2,{x,0},{list,[{atom,v},{x,0}]}}.
    {put_list,{x,0},nil,{x,0}}.
    {put_tuple2,{x,0},{list,[{atom,a},{x,0},nil]}}.
    {deallocate,0}.
    return.
  {label,16}.
    {test,is_nil,{f,17},[{x,4}]}.
    {allocate,1,7}.
    {move,{x,6},{y,0}}.
    {move,{x,5},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2462/next-probe-two/branch_products.erl",
                     22}]}.
    {call_ext,1,{extfunc,erlang,atom_to_list,1}}.
    {swap,{y,0},{x,0}}.
    {call_ext,1,{extfunc,erlang,atom_to_list,1}}.
    {test_heap,14,1}.
    {put_tuple2,{x,0},{list,[{atom,v},{x,0}]}}.
    {put_list,{x,0},nil,{x,0}}.
    {put_tuple2,{x,1},{list,[{atom,k},{y,0}]}}.
    {put_list,{x,1},{x,0},{x,0}}.
    {put_tuple2,{x,0},{list,[{atom,a},{x,0},nil]}}.
    {deallocate,1}.
    return.
  {label,17}.
    {allocate,2,7}.
    {move,{x,5},{y,0}}.
    {move,{x,6},{y,1}}.
    {move,{x,4},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2462/next-probe-two/branch_products.erl",
                     23}]}.
    {call_ext,1,{extfunc,erlang,atom_to_list,1}}.
    {swap,{y,0},{x,0}}.
    {call_ext,1,{extfunc,erlang,atom_to_list,1}}.
    {swap,{y,1},{x,0}}.
    {call_ext,1,{extfunc,erlang,atom_to_list,1}}.
    {test_heap,19,1}.
    {put_tuple2,{x,0},{list,[{atom,v},{x,0}]}}.
    {put_list,{x,0},nil,{x,0}}.
    {put_tuple2,{x,1},{list,[{atom,k},{y,1}]}}.
    {put_list,{x,1},{x,0},{x,0}}.
    {put_tuple2,{x,1},{list,[{atom,g},{y,0}]}}.
    {put_list,{x,1},{x,0},{x,0}}.
    {put_tuple2,{x,0},{list,[{atom,a},{x,0},nil]}}.
    {deallocate,2}.
    return.
  {label,18}.
    {allocate,4,7}.
    {move,{x,5},{y,0}}.
    {move,{x,6},{y,1}}.
    {move,{x,2},{y,2}}.
    {move,{x,1},{y,3}}.
    {move,{x,4},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2462/next-probe-two/branch_products.erl",
                     31}]}.
    {call,3,{f,38}}. % wrap/3
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,2,true,#{1 => {t_atom,[wrapped]}}}}]}}.
    {move,{y,0},{x,3}}.
    {move,{y,3},{x,1}}.
    {move,{x,0},{y,0}}.
    {move,{y,2},{x,2}}.
    {move,{x,3},{x,0}}.
    {call,3,{f,38}}. % wrap/3
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,2,true,#{1 => {t_atom,[wrapped]}}}}]}}.
    {test_heap,{alloc,[{words,0},{floats,0},{funs,1}]},1}.
    {make_fun3,{f,38},0,0,{x,1},{list,[]}}.
    {'%',{var_info,{x,1},
                   [{fun_type,{t_tuple,2,true,#{1 => {t_atom,[wrapped]}}}}]}}.
    {move,{y,1},{x,4}}.
    {move,{y,3},{x,2}}.
    {move,{x,0},{y,3}}.
    {move,{y,2},{x,3}}.
    {move,{x,1},{x,0}}.
    {move,{x,4},{x,1}}.
    {move,{y,0},{y,2}}.
    {trim,2,2}.
    {call,4,{f,36}}. % apply_many/4
    {'%',{var_info,{x,0},
                   [{type,{t_list,{t_tuple,2,true,#{1 => {t_atom,[wrapped]}}},
                                  nil}}]}}.
    {test_heap,7,1}.
    {put_list,{y,1},{x,0},{x,0}}.
    {put_list,{y,0},{x,0},{x,0}}.
    {put_tuple2,{x,0},{list,[{atom,all},{x,0}]}}.
    {deallocate,2}.
    return.
  {label,19}.
    {test,is_eq_exact,{f,20},[{x,5},{integer,0}]}.
    {test,is_eq_exact,{f,21},[{x,6},{integer,0}]}.
    {move,{literal,{bin,[{v,"empty"}],[]}},{x,0}}.
    return.
  {label,20}.
    {test,is_eq_exact,{f,21},[{x,6},{integer,0}]}.
    {allocate_heap,0,2,6}.
    {put_list,{x,5},nil,{x,1}}.
    {move,{literal,"~w"},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2462/next-probe-two/branch_products.erl",
                     26}]}.
    {call_ext,2,{extfunc,io_lib,fwrite,2}}.
    {test_heap,9,1}.
    {put_tuple2,{x,0},{list,[{atom,v},{x,0}]}}.
    {put_list,{x,0},nil,{x,0}}.
    {put_tuple2,{x,0},{list,[{atom,bin},{x,0},nil]}}.
    {deallocate,0}.
    return.
  {label,21}.
    {test,is_eq_exact,{f,22},[{x,5},{integer,0}]}.
    {allocate_heap,0,2,7}.
    {put_list,{x,6},nil,{x,1}}.
    {move,{literal,"~w"},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2462/next-probe-two/branch_products.erl",
                     27}]}.
    {call_ext,2,{extfunc,io_lib,fwrite,2}}.
    {test_heap,9,1}.
    {put_tuple2,{x,0},{list,[{atom,v},{x,0}]}}.
    {put_list,{x,0},nil,{x,0}}.
    {put_tuple2,{x,0},{list,[{atom,bin},{x,0},nil]}}.
    {deallocate,0}.
    return.
  {label,22}.
    {allocate_heap,0,4,7}.
    {put_list,{x,6},nil,{x,0}}.
    {put_list,{x,5},{x,0},{x,1}}.
    {move,{literal,"~w:~w"},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2462/next-probe-two/branch_products.erl",
                     28}]}.
    {call_ext,2,{extfunc,io_lib,fwrite,2}}.
    {test_heap,9,1}.
    {put_tuple2,{x,0},{list,[{atom,v},{x,0}]}}.
    {put_list,{x,0},nil,{x,0}}.
    {put_tuple2,{x,0},{list,[{atom,bin},{x,0},nil]}}.
    {deallocate,0}.
    return.
  {label,23}.
    {get_tuple_element,{x,0},0,{x,3}}.
    {test,is_eq_exact,{f,1},[{x,3},{atom,none}]}.
    {move,{atom,none},{x,0}}.
    return.
  {label,24}.
    {line,[{location,"artifacts/beam-local/part-2462/next-probe-two/branch_products.erl",
                     14}]}.
    {badmatch,{x,0}}.
  {label,25}.
    {badrecord,{y,1}}.
  {label,26}.
    {line,[{location,"artifacts/beam-local/part-2462/next-probe-two/branch_products.erl",
                     17}]}.
    {badmatch,{x,0}}.
  {label,27}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{y,0},{x,0}]}}.
    {line,[{location,"artifacts/beam-local/part-2462/next-probe-two/branch_products.erl",
                     11}]}.
    {case_end,{x,0}}.


{function, enabled, 2, 29}.
  {label,28}.
    {line,[{location,"artifacts/beam-local/part-2462/next-probe-two/branch_products.erl",
                     33}]}.
    {func_info,{atom,branch_products},{atom,enabled},2}.
  {label,29}.
    {'%',{var_info,{x,1},[{type,{t_integer,{0,288230376151711743}}}]}}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1}]}}.
    {bif,get,
         {f,0},
         [{tr,{x,0},
              {t_tuple,2,true,#{2 => {t_integer,{0,288230376151711743}}}}}],
         {x,0}}.
    return.


{function, info, 2, 31}.
  {label,30}.
    {line,[{location,"artifacts/beam-local/part-2462/next-probe-two/branch_products.erl",
                     34}]}.
    {func_info,{atom,branch_products},{atom,info},2}.
  {label,31}.
    {test,is_eq_exact,{f,32},[{x,1},{atom,bad}]}.
    {bif,get,{f,0},[{atom,failure}],{x,0}}.
    return.
  {label,32}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1}]}}.
    return.


{function, path, 2, 34}.
  {label,33}.
    {line,[{location,"artifacts/beam-local/part-2462/next-probe-two/branch_products.erl",
                     36}]}.
    {func_info,{atom,branch_products},{atom,path},2}.
  {label,34}.
    {allocate,1,2}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{x,1}}.
    {move,{atom,last},{x,0}}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {move,{y,0},{x,0}}.
    {deallocate,1}.
    return.


{function, apply_many, 4, 36}.
  {label,35}.
    {line,[{location,"artifacts/beam-local/part-2462/next-probe-two/branch_products.erl",
                     37}]}.
    {func_info,{atom,branch_products},{atom,apply_many},4}.
  {label,36}.
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_fun,3,
                     {wrap,3},
                     {t_tuple,2,true,#{1 => {t_atom,[wrapped]}}}}}]}}.
    {swap,{x,0},{x,1}}.
    {call_only,4,{f,44}}. % '-apply_many/4-lc$^0/1-0-'/4


{function, wrap, 3, 38}.
  {label,37}.
    {line,[{location,"artifacts/beam-local/part-2462/next-probe-two/branch_products.erl",
                     38}]}.
    {func_info,{atom,branch_products},{atom,wrap},3}.
  {label,38}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,wrapped},{x,0}]}}.
    return.


{function, module_info, 0, 40}.
  {label,39}.
    {line,[]}.
    {func_info,{atom,branch_products},{atom,module_info},0}.
  {label,40}.
    {move,{atom,branch_products},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 42}.
  {label,41}.
    {line,[]}.
    {func_info,{atom,branch_products},{atom,module_info},1}.
  {label,42}.
    {move,{x,0},{x,1}}.
    {move,{atom,branch_products},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-apply_many/4-lc$^0/1-0-', 4, 44}.
  {label,43}.
    {line,[{location,"artifacts/beam-local/part-2462/next-probe-two/branch_products.erl",
                     37}]}.
    {func_info,{atom,branch_products},{atom,'-apply_many/4-lc$^0/1-0-'},4}.
  {label,44}.
    {'%',
        {var_info,
            {x,1},
            [{type,
                 {t_fun,3,
                     {wrap,3},
                     {t_tuple,2,true,#{1 => {t_atom,[wrapped]}}}}}]}}.
    {test,is_nonempty_list,{f,45},[{x,0}]}.
    {allocate,4,4}.
    {move,{x,3},{y,1}}.
    {move,{x,2},{y,2}}.
    {move,{x,1},{y,3}}.
    {get_list,{x,0},{x,0},{y,0}}.
    {move,{x,2},{x,1}}.
    {move,{x,3},{x,2}}.
    {call,3,{f,38}}. % wrap/3
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,2,true,#{1 => {t_atom,[wrapped]}}}}]}}.
    {move,{y,0},{x,4}}.
    {move,{y,2},{x,2}}.
    {move,{y,3},{x,1}}.
    {move,{x,0},{y,3}}.
    {move,{y,1},{x,3}}.
    {trim,3,1}.
    {move,{x,4},{x,0}}.
    {call,4,{f,44}}. % '-apply_many/4-lc$^0/1-0-'/4
    {'%',{var_info,{x,0},
                   [{type,{t_list,{t_tuple,2,true,#{1 => {t_atom,[wrapped]}}},
                                  nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,45}.
    {test,is_nil,{f,46},[{x,0}]}.
    return.
  {label,46}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.
