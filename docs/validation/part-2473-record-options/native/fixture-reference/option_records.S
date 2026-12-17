{module, option_records}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{run,2}]}.

{attributes, []}.

{labels, 24}.


{function, run, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2473/next-probe/option_records.erl",
                     4}]}.
    {func_info,{atom,option_records},{atom,run},2}.
  {label,2}.
    {test,is_nonempty_list,{f,18},[{x,0}]}.
    {get_list,{x,0},{x,2},{x,3}}.
    {test,is_tuple,{f,19},[{x,2}]}.
    {test,test_arity,{f,19},[{x,2},2]}.
    {test,is_tagged_tuple,{f,1},[{x,1},18,{atom,state}]}.
    {get_tuple_element,{x,2},0,{x,0}}.
    {get_tuple_element,{x,2},1,{x,4}}.
    {select_val,{x,0},
                {f,17},
                {list,[{atom,flag},
                       {f,13},
                       {atom,id},
                       {f,11},
                       {atom,kind},
                       {f,6},
                       {atom,size},
                       {f,3}]}}.
  {label,3}.
    {test,is_eq_exact,{f,4},[{x,4},{atom,any}]}.
    {test_heap,19,4}.
    {update_record,{atom,reuse},
                   18,
                   {tr,{x,1},{t_tuple,18,true,#{1 => {t_atom,[state]}}}},
                   {x,1},
                   {list,[3,{atom,any}]}}.
    {move,{x,3},{x,0}}.
    {call_only,2,{f,2}}. % run/2
  {label,4}.
    {test,is_integer,{f,5},[{x,4}]}.
    {test,is_ge,{f,5},[{tr,{x,4},{t_integer,any}},{integer,1}]}.
    {test_heap,19,5}.
    {update_record,{atom,reuse},
                   18,
                   {tr,{x,1},{t_tuple,18,true,#{1 => {t_atom,[state]}}}},
                   {x,1},
                   {list,[3,{tr,{x,4},{t_integer,{1,'+inf'}}}]}}.
    {move,{x,3},{x,0}}.
    {call_only,2,{f,2}}. % run/2
  {label,5}.
    {test_heap,3,3}.
    {put_tuple2,{x,0},{list,[{atom,invalid},{x,2}]}}.
    {line,[{location,"artifacts/beam-local/part-2473/next-probe/option_records.erl",
                     14}]}.
    {call_ext_only,1,{extfunc,erlang,exit,1}}.
  {label,6}.
    {test,is_ne_exact,{f,7},[{x,4},{integer,0}]}.
    {test,is_eq_exact,{f,8},[{x,4},{atom,small}]}.
  {label,7}.
    {test_heap,19,4}.
    {update_record,{atom,reuse},
                   18,
                   {tr,{x,1},{t_tuple,18,true,#{1 => {t_atom,[state]}}}},
                   {x,1},
                   {list,[4,{atom,small}]}}.
    {move,{x,3},{x,0}}.
    {call_only,2,{f,2}}. % run/2
  {label,8}.
    {test,is_ne_exact,{f,9},[{x,4},{integer,1}]}.
    {test,is_eq_exact,{f,10},[{x,4},{atom,large}]}.
  {label,9}.
    {test_heap,19,4}.
    {update_record,{atom,reuse},
                   18,
                   {tr,{x,1},{t_tuple,18,true,#{1 => {t_atom,[state]}}}},
                   {x,1},
                   {list,[4,{atom,large}]}}.
    {move,{x,3},{x,0}}.
    {call_only,2,{f,2}}. % run/2
  {label,10}.
    {test_heap,3,3}.
    {put_tuple2,{x,0},{list,[{atom,invalid},{x,2}]}}.
    {line,[{location,"artifacts/beam-local/part-2473/next-probe/option_records.erl",
                     19}]}.
    {call_ext_only,1,{extfunc,erlang,exit,1}}.
  {label,11}.
    {test,is_atom,{f,12},[{x,4}]}.
    {test_heap,19,5}.
    {update_record,{atom,reuse},
                   18,
                   {tr,{x,1},{t_tuple,18,true,#{1 => {t_atom,[state]}}}},
                   {x,1},
                   {list,[5,{tr,{x,4},{t_atom,any}}]}}.
    {move,{x,3},{x,0}}.
    {call_only,2,{f,2}}. % run/2
  {label,12}.
    {test_heap,3,3}.
    {put_tuple2,{x,0},{list,[{atom,invalid},{x,2}]}}.
    {line,[{location,"artifacts/beam-local/part-2473/next-probe/option_records.erl",
                     23}]}.
    {call_ext_only,1,{extfunc,erlang,exit,1}}.
  {label,13}.
    {select_val,{x,4},{f,16},{list,[{atom,false},{f,15},{atom,true},{f,14}]}}.
  {label,14}.
    {test_heap,19,4}.
    {update_record,{atom,reuse},
                   18,
                   {tr,{x,1},{t_tuple,18,true,#{1 => {t_atom,[state]}}}},
                   {x,1},
                   {list,[2,{atom,true}]}}.
    {move,{x,3},{x,0}}.
    {call_only,2,{f,2}}. % run/2
  {label,15}.
    {test_heap,19,4}.
    {update_record,{atom,reuse},
                   18,
                   {tr,{x,1},{t_tuple,18,true,#{1 => {t_atom,[state]}}}},
                   {x,1},
                   {list,[2,{atom,false}]}}.
    {move,{x,3},{x,0}}.
    {call_only,2,{f,2}}. % run/2
  {label,16}.
    {test_heap,3,3}.
    {put_tuple2,{x,0},{list,[{atom,invalid},{x,2}]}}.
    {line,[{location,"artifacts/beam-local/part-2473/next-probe/option_records.erl",
                     9}]}.
    {call_ext_only,1,{extfunc,erlang,exit,1}}.
  {label,17}.
    {test_heap,3,3}.
    {put_tuple2,{x,0},{list,[{atom,invalid},{x,2}]}}.
    {line,[{location,"artifacts/beam-local/part-2473/next-probe/option_records.erl",
                     25}]}.
    {call_ext_only,1,{extfunc,erlang,exit,1}}.
  {label,18}.
    {test,is_nil,{f,19},[{x,0}]}.
    {test,is_tagged_tuple,{f,1},[{x,1},18,{atom,state}]}.
    {move,{x,1},{x,0}}.
    return.
  {label,19}.
    {test,is_tagged_tuple,{f,1},[{x,1},18,{atom,state}]}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,invalid},{x,0}]}}.
    {line,[{location,"artifacts/beam-local/part-2473/next-probe/option_records.erl",
                     28}]}.
    {call_ext_only,1,{extfunc,erlang,exit,1}}.


{function, module_info, 0, 21}.
  {label,20}.
    {line,[]}.
    {func_info,{atom,option_records},{atom,module_info},0}.
  {label,21}.
    {move,{atom,option_records},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 23}.
  {label,22}.
    {line,[]}.
    {func_info,{atom,option_records},{atom,module_info},1}.
  {label,23}.
    {move,{x,0},{x,1}}.
    {move,{atom,option_records},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
