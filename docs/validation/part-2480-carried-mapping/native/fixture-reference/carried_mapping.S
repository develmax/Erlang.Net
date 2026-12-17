{module, carried_mapping}.  %% version = 0

{exports, [{five,5},
           {four,4},
           {init,1},
           {module_info,0},
           {module_info,1},
           {run,2},
           {three,3}]}.

{attributes, []}.

{labels, 33}.


{function, run, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2480/next-probe/carried_mapping.erl",
                     3}]}.
    {func_info,{atom,carried_mapping},{atom,run},2}.
  {label,2}.
    {test,is_nonempty_list,{f,3},[{x,1}]}.
    {allocate,2,2}.
    {move,{x,0},{y,1}}.
    {get_list,{x,1},{x,1},{y,0}}.
    {call,2,{f,20}}. % map/2
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{}}}]}}.
    {swap,{y,1},{x,0}}.
    {move,{y,0},{x,1}}.
    {trim,1,1}.
    {call,2,{f,2}}. % run/2
    {'%',{var_info,{x,0},[{type,{t_list,{t_tuple,2,true,#{}},nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,3}.
    {test,is_nil,{f,4},[{x,1}]}.
    {move,nil,{x,0}}.
    return.
  {label,4}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{atom,invalid},{x,1}]}}.
    {call_only,1,{f,28}}. % fail/1


{function, init, 1, 6}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2480/next-probe/carried_mapping.erl",
                     6}]}.
    {func_info,{atom,carried_mapping},{atom,init},1}.
  {label,6}.
    {test,is_list,{f,5},[{x,0}]}.
    {move,{integer,3},{x,2}}.
    {move,{integer,2},{x,1}}.
    {move,{x,0},{x,3}}.
    {move,{integer,1},{x,0}}.
    {call_only,4,{f,8}}. % loop/4


{function, loop, 4, 8}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2480/next-probe/carried_mapping.erl",
                     7}]}.
    {func_info,{atom,carried_mapping},{atom,loop},4}.
  {label,8}.
    {'%',{var_info,{x,0},[{type,{t_integer,{1,1}}}]}}.
    {'%',{var_info,{x,1},[{type,{t_integer,{2,2}}}]}}.
    {'%',{var_info,{x,2},[{type,{t_integer,{3,3}}}]}}.
    {test,is_nonempty_list,{f,9},[{x,3}]}.
    {allocate,1,4}.
    {get_list,{x,3},{x,3},{y,0}}.
    {line,[{location,"artifacts/beam-local/part-2480/next-probe/carried_mapping.erl",
                     8}]}.
    {call,4,{f,24}}. % map/4
    {'%',{var_info,{x,0},[{type,{t_tuple,4,true,#{}}}]}}.
    {move,{y,0},{x,3}}.
    {move,{x,0},{y,0}}.
    {move,{integer,2},{x,1}}.
    {move,{integer,3},{x,2}}.
    {move,{integer,1},{x,0}}.
    {call,4,{f,8}}. % loop/4
    {'%',{var_info,{x,0},[{type,{t_list,{t_tuple,4,true,#{}},nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,9}.
    {test,is_nil,{f,7},[{x,3}]}.
    {move,nil,{x,0}}.
    return.


{function, three, 3, 11}.
  {label,10}.
    {line,[{location,"artifacts/beam-local/part-2480/next-probe/carried_mapping.erl",
                     9}]}.
    {func_info,{atom,carried_mapping},{atom,three},3}.
  {label,11}.
    {test,is_nonempty_list,{f,12},[{x,2}]}.
    {allocate,3,3}.
    {move,{x,1},{y,1}}.
    {move,{x,0},{y,2}}.
    {get_list,{x,2},{x,2},{y,0}}.
    {line,[{location,"artifacts/beam-local/part-2480/next-probe/carried_mapping.erl",
                     10}]}.
    {call,3,{f,22}}. % map/3
    {'%',{var_info,{x,0},[{type,{t_tuple,3,true,#{}}}]}}.
    {move,{y,1},{x,1}}.
    {move,{y,2},{x,3}}.
    {move,{x,0},{y,2}}.
    {move,{y,0},{x,2}}.
    {trim,2,1}.
    {move,{x,3},{x,0}}.
    {call,3,{f,11}}. % three/3
    {'%',{var_info,{x,0},[{type,{t_list,{t_tuple,3,true,#{}},nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,12}.
    {test,is_nil,{f,10},[{x,2}]}.
    {move,nil,{x,0}}.
    return.


{function, four, 4, 14}.
  {label,13}.
    {line,[{location,"artifacts/beam-local/part-2480/next-probe/carried_mapping.erl",
                     11}]}.
    {func_info,{atom,carried_mapping},{atom,four},4}.
  {label,14}.
    {test,is_nonempty_list,{f,15},[{x,3}]}.
    {allocate,4,4}.
    {move,{x,2},{y,1}}.
    {move,{x,1},{y,2}}.
    {move,{x,0},{y,3}}.
    {get_list,{x,3},{x,3},{y,0}}.
    {line,[{location,"artifacts/beam-local/part-2480/next-probe/carried_mapping.erl",
                     12}]}.
    {call,4,{f,24}}. % map/4
    {'%',{var_info,{x,0},[{type,{t_tuple,4,true,#{}}}]}}.
    {move,{y,1},{x,2}}.
    {move,{y,2},{x,1}}.
    {move,{y,3},{x,4}}.
    {move,{x,0},{y,3}}.
    {move,{y,0},{x,3}}.
    {trim,3,1}.
    {move,{x,4},{x,0}}.
    {call,4,{f,14}}. % four/4
    {'%',{var_info,{x,0},[{type,{t_list,{t_tuple,4,true,#{}},nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,15}.
    {test,is_nil,{f,13},[{x,3}]}.
    {move,nil,{x,0}}.
    return.


{function, five, 5, 17}.
  {label,16}.
    {line,[{location,"artifacts/beam-local/part-2480/next-probe/carried_mapping.erl",
                     13}]}.
    {func_info,{atom,carried_mapping},{atom,five},5}.
  {label,17}.
    {test,is_nonempty_list,{f,18},[{x,4}]}.
    {allocate,5,5}.
    {move,{x,3},{y,1}}.
    {move,{x,2},{y,2}}.
    {move,{x,1},{y,3}}.
    {move,{x,0},{y,4}}.
    {get_list,{x,4},{x,4},{y,0}}.
    {line,[{location,"artifacts/beam-local/part-2480/next-probe/carried_mapping.erl",
                     14}]}.
    {call,5,{f,26}}. % map/5
    {'%',{var_info,{x,0},[{type,{t_tuple,5,true,#{}}}]}}.
    {move,{y,1},{x,3}}.
    {move,{y,2},{x,2}}.
    {move,{y,3},{x,1}}.
    {move,{y,4},{x,5}}.
    {move,{x,0},{y,4}}.
    {move,{y,0},{x,4}}.
    {trim,4,1}.
    {move,{x,5},{x,0}}.
    {call,5,{f,17}}. % five/5
    {'%',{var_info,{x,0},[{type,{t_list,{t_tuple,5,true,#{}},nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,18}.
    {test,is_nil,{f,16},[{x,4}]}.
    {move,nil,{x,0}}.
    return.


{function, map, 2, 20}.
  {label,19}.
    {line,[{location,"artifacts/beam-local/part-2480/next-probe/carried_mapping.erl",
                     15}]}.
    {func_info,{atom,carried_mapping},{atom,map},2}.
  {label,20}.
    {allocate,2,2}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{y,1}}.
    {move,{atom,last},{x,0}}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {test_heap,3,0}.
    {put_tuple2,{x,0},{list,[{y,1},{y,0}]}}.
    {deallocate,2}.
    return.


{function, map, 3, 22}.
  {label,21}.
    {line,[{location,"artifacts/beam-local/part-2480/next-probe/carried_mapping.erl",
                     16}]}.
    {func_info,{atom,carried_mapping},{atom,map},3}.
  {label,22}.
    {test_heap,4,3}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1},{x,2}]}}.
    return.


{function, map, 4, 24}.
  {label,23}.
    {line,[{location,"artifacts/beam-local/part-2480/next-probe/carried_mapping.erl",
                     17}]}.
    {func_info,{atom,carried_mapping},{atom,map},4}.
  {label,24}.
    {test_heap,5,4}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1},{x,2},{x,3}]}}.
    return.


{function, map, 5, 26}.
  {label,25}.
    {line,[{location,"artifacts/beam-local/part-2480/next-probe/carried_mapping.erl",
                     18}]}.
    {func_info,{atom,carried_mapping},{atom,map},5}.
  {label,26}.
    {test_heap,6,5}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1},{x,2},{x,3},{x,4}]}}.
    return.


{function, fail, 1, 28}.
  {label,27}.
    {line,[{location,"artifacts/beam-local/part-2480/next-probe/carried_mapping.erl",
                     19}]}.
    {func_info,{atom,carried_mapping},{atom,fail},1}.
  {label,28}.
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_tuple,2,true,
                     #{1 => {t_atom,[invalid]},
                       2 =>
                           {t_union,
                               {t_atom,any},
                               {t_cons,any,any},
                               {t_number,any},
                               {t_tuple,0,false,#{}},
                               {t_record,nil,#{}},
                               other}}}}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.


{function, module_info, 0, 30}.
  {label,29}.
    {line,[]}.
    {func_info,{atom,carried_mapping},{atom,module_info},0}.
  {label,30}.
    {move,{atom,carried_mapping},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 32}.
  {label,31}.
    {line,[]}.
    {func_info,{atom,carried_mapping},{atom,module_info},1}.
  {label,32}.
    {move,{x,0},{x,1}}.
    {move,{atom,carried_mapping},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
