{module, projection_map}.  %% version = 0

{exports, [{describe,2},{module_info,0},{module_info,1}]}.

{attributes, []}.

{labels, 19}.


{function, describe, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2383/next-probe/projection_map.erl",
                     3}]}.
    {func_info,{atom,projection_map},{atom,describe},2}.
  {label,2}.
    {test,is_nonempty_list,{f,1},[{x,1}]}.
    {get_hd,{x,1},{x,2}}.
    {test,is_tuple,{f,1},[{x,2}]}.
    {test,test_arity,{f,1},[{x,2},4]}.
    {allocate,1,3}.
    {move,{x,0},{y,0}}.
    {get_tuple_element,{x,2},3,{x,1}}.
    {move,{literal,#{}},{x,2}}.
    {move,{atom,details},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2383/next-probe/projection_map.erl",
                     4}]}.
    {call_ext,3,{extfunc,proplists,get_value,3}}.
    {test,is_map,{f,13},[{x,0}]}.
    {get_map_elements,{f,3},
                      {tr,{x,0},{t_map,any,any}},
                      {list,[{atom,code},{x,0}]}}.
    {jump,{f,4}}.
  {label,3}.
    {move,{atom,missing},{x,0}}.
  {label,4}.
    {test,is_tuple,{f,9},[{x,0}]}.
    {select_tuple_arity,{tr,{x,0},{t_tuple,0,false,#{}}},
                        {f,14},
                        {list,[2,{f,6},3,{f,5}]}}.
  {label,5}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {test,is_eq_exact,{f,14},[{x,1},{atom,argument}]}.
    {test_heap,2,1}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {put_list,{x,0},nil,{x,1}}.
    {move,{literal,"count ~B"},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2383/next-probe/projection_map.erl",
                     11}]}.
    {call_ext,2,{extfunc,io_lib,format,2}}.
    {jump,{f,12}}.
  {label,6}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},1,{x,2}}.
    {select_val,{x,1},{f,14},{list,[{atom,argument},{f,8},{atom,type},{f,7}]}}.
  {label,7}.
    {test_heap,2,3}.
    {put_list,{x,2},nil,{x,1}}.
    {move,{literal,"type ~p"},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2383/next-probe/projection_map.erl",
                     9}]}.
    {call_ext,2,{extfunc,io_lib,format,2}}.
    {jump,{f,12}}.
  {label,8}.
    {test_heap,2,3}.
    {put_list,{x,2},nil,{x,1}}.
    {move,{literal,"value ~p"},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2383/next-probe/projection_map.erl",
                     10}]}.
    {call_ext,2,{extfunc,io_lib,format,2}}.
    {jump,{f,12}}.
  {label,9}.
    {select_val,{x,0},
                {f,14},
                {list,[{atom,absent},{f,11},{atom,invalid},{f,10}]}}.
  {label,10}.
    {move,{literal,"not valid"},{x,0}}.
    {jump,{f,12}}.
  {label,11}.
    {move,{literal,"not present"},{x,0}}.
  {label,12}.
    {test_heap,2,1}.
    {put_list,{x,0},nil,{x,1}}.
    {move,{literal,"~s"},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2383/next-probe/projection_map.erl",
                     13}]}.
    {call_ext,2,{extfunc,io_lib,format,2}}.
    {test_heap,4,1}.
    {put_list,{y,0},nil,{x,1}}.
    {put_list,{atom,projection_map},{x,1},{x,1}}.
    {move,{x,0},{y,0}}.
    {move,{literal,"~p: ~p"},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2383/next-probe/projection_map.erl",
                     14}]}.
    {call_ext,2,{extfunc,io_lib,format,2}}.
    {put_map_assoc,{f,0},
                   {literal,#{}},
                   {x,0},
                   1,
                   {list,[{atom,description},{y,0},{atom,label},{x,0}]}}.
    {deallocate,1}.
    return.
  {label,13}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,badmap},{x,0}]}}.
    {line,[]}.
    {call_ext_last,1,{extfunc,erlang,error,1},1}.
  {label,14}.
    {line,[{location,"artifacts/beam-local/part-2383/next-probe/projection_map.erl",
                     6}]}.
    {case_end,{x,0}}.


{function, module_info, 0, 16}.
  {label,15}.
    {line,[]}.
    {func_info,{atom,projection_map},{atom,module_info},0}.
  {label,16}.
    {move,{atom,projection_map},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 18}.
  {label,17}.
    {line,[]}.
    {func_info,{atom,projection_map},{atom,module_info},1}.
  {label,18}.
    {move,{x,0},{x,1}}.
    {move,{atom,projection_map},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
