{module, nested_dispatch}.  %% version = 0

{exports, [{filter,2},{module_info,0},{module_info,1},{show,1}]}.

{attributes, []}.

{labels, 22}.


{function, filter, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2392/next-probe/nested_dispatch.erl",
                     3}]}.
    {func_info,{atom,nested_dispatch},{atom,filter},2}.
  {label,2}.
    {test,is_map,{f,4},[{x,0}]}.
    {get_map_elements,{f,4},
                      {tr,{x,0},{t_map,any,any}},
                      {list,[{atom,outer},{x,1}]}}.
    {test,is_map,{f,4},[{x,1}]}.
    {get_map_elements,{f,4},
                      {tr,{x,1},{t_map,any,any}},
                      {list,[{atom,inner},{x,1}]}}.
    {test,is_map,{f,4},[{x,1}]}.
    {get_map_elements,{f,4},
                      {tr,{x,1},{t_map,any,any}},
                      {list,[{atom,mode},{x,1},{atom,kind},{x,2}]}}.
    {test,is_eq_exact,{f,4},[{x,2},{atom,item}]}.
    {test,is_ne_exact,{f,4},[{x,1},{atom,skip}]}.
    {allocate,1,1}.
    {move,{x,0},{y,0}}.
    {move,{literal,[allow]},{x,1}}.
    {move,{atom,allow},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2392/next-probe/nested_dispatch.erl",
                     4}]}.
    {call_ext,2,{extfunc,lists,member,2}}.
    {test,is_eq_exact,{f,3},[{x,0},{atom,true}]}.
    {move,{y,0},{x,0}}.
    {call_last,1,{f,6},1}. % forward/1
  {label,3}.
    {move,{atom,ignored},{x,0}}.
    {deallocate,1}.
    return.
  {label,4}.
    {allocate,0,1}.
    {line,[{location,"artifacts/beam-local/part-2392/next-probe/nested_dispatch.erl",
                     9}]}.
    {call,1,{f,6}}. % forward/1
    {'%',{var_info,{x,0},[{type,{t_atom,[sent]}}]}}.
    {move,{atom,ignored},{x,0}}.
    {deallocate,0}.
    return.


{function, forward, 1, 6}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2392/next-probe/nested_dispatch.erl",
                     11}]}.
    {func_info,{atom,nested_dispatch},{atom,forward},1}.
  {label,6}.
    {allocate,0,1}.
    {move,{x,0},{x,1}}.
    {move,{atom,last},{x,0}}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {move,{atom,sent},{x,0}}.
    {deallocate,0}.
    return.


{function, show, 1, 8}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2392/next-probe/nested_dispatch.erl",
                     12}]}.
    {func_info,{atom,nested_dispatch},{atom,show},1}.
  {label,8}.
    {test,is_map,{f,7},[{x,0}]}.
    {call_only,1,{f,10}}. % route/1


{function, route, 1, 10}.
  {label,9}.
    {line,[{location,"artifacts/beam-local/part-2392/next-probe/nested_dispatch.erl",
                     13}]}.
    {func_info,{atom,nested_dispatch},{atom,route},1}.
  {label,10}.
    {'%',{var_info,{x,0},[{type,{t_map,any,any}}]}}.
    {get_map_elements,{f,9},
                      {tr,{x,0},{t_map,any,any}},
                      {list,[{atom,value},{x,2},{atom,data},{x,1}]}}.
    {test,is_map,{f,9},[{x,1}]}.
    {get_map_elements,{f,9},
                      {tr,{x,1},{t_map,any,any}},
                      {list,[{atom,id},{x,3}]}}.
    {get_map_elements,{f,11},
                      {tr,{x,1},{t_map,any,any}},
                      {list,[{atom,extra},{x,0}]}}.
    {test,is_map,{f,11},[{x,0}]}.
    {get_map_elements,{f,11},
                      {tr,{x,0},{t_map,any,any}},
                      {list,[{atom,code},{x,0}]}}.
    {test,is_tagged_tuple,{f,11},[{x,2},2,{atom,entry}]}.
    {allocate,2,4}.
    {move,{x,0},{y,0}}.
    {move,{x,2},{y,1}}.
    {move,{x,3},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2392/next-probe/nested_dispatch.erl",
                     14}]}.
    {call,1,{f,13}}. % mark/1
    {get_tuple_element,{y,1},1,{x,1}}.
    {move,{y,0},{x,0}}.
    {call_last,2,{f,15},2}. % deliver/2
  {label,11}.
    {allocate,1,4}.
    {move,{x,2},{y,0}}.
    {move,{x,3},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2392/next-probe/nested_dispatch.erl",
                     17}]}.
    {call,1,{f,13}}. % mark/1
    {move,{y,0},{x,0}}.
    {call_last,1,{f,17},1}. % raw/1


{function, mark, 1, 13}.
  {label,12}.
    {line,[{location,"artifacts/beam-local/part-2392/next-probe/nested_dispatch.erl",
                     19}]}.
    {func_info,{atom,nested_dispatch},{atom,mark},1}.
  {label,13}.
    {move,{x,0},{x,1}}.
    {move,{atom,id},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,put,2}}.


{function, deliver, 2, 15}.
  {label,14}.
    {line,[{location,"artifacts/beam-local/part-2392/next-probe/nested_dispatch.erl",
                     20}]}.
    {func_info,{atom,nested_dispatch},{atom,deliver},2}.
  {label,15}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1}]}}.
    return.


{function, raw, 1, 17}.
  {label,16}.
    {line,[{location,"artifacts/beam-local/part-2392/next-probe/nested_dispatch.erl",
                     21}]}.
    {func_info,{atom,nested_dispatch},{atom,raw},1}.
  {label,17}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,raw},{x,0}]}}.
    return.


{function, module_info, 0, 19}.
  {label,18}.
    {line,[]}.
    {func_info,{atom,nested_dispatch},{atom,module_info},0}.
  {label,19}.
    {move,{atom,nested_dispatch},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 21}.
  {label,20}.
    {line,[]}.
    {func_info,{atom,nested_dispatch},{atom,module_info},1}.
  {label,21}.
    {move,{x,0},{x,1}}.
    {move,{atom,nested_dispatch},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
