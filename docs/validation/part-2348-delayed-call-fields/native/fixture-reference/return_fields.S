{module, return_fields}.  %% version = 0

{exports, [{get,2},{module_info,0},{module_info,1}]}.

{attributes, []}.

{labels, 12}.


{function, get, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2348/return-probe/return_fields.erl",
                     4}]}.
    {func_info,{atom,return_fields},{atom,get},2}.
  {label,2}.
    {test,is_tagged_tuple,{f,1},[{x,1},6,{atom,settings}]}.
    {allocate,4,2}.
    {init_yregs,{list,[{y,0},{y,1}]}}.
    {move,{x,1},{y,2}}.
    {move,{x,0},{y,3}}.
    {get_tuple_element,{x,1},1,{x,2}}.
    {move,{x,0},{x,1}}.
    {move,{atom,a},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2348/return-probe/return_fields.erl",
                     5}]}.
    {call_ext,3,{extfunc,proplists,get_value,3}}.
    {get_tuple_element,{y,2},2,{x,2}}.
    {move,{x,0},{y,1}}.
    {move,{y,3},{x,1}}.
    {move,{atom,b},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2348/return-probe/return_fields.erl",
                     6}]}.
    {call_ext,3,{extfunc,proplists,get_value,3}}.
    {get_tuple_element,{y,2},3,{x,2}}.
    {move,{x,0},{y,0}}.
    {move,{y,3},{x,1}}.
    {move,{atom,c},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2348/return-probe/return_fields.erl",
                     7}]}.
    {call_ext,3,{extfunc,proplists,get_value,3}}.
    {get_tuple_element,{y,2},5,{x,1}}.
    {swap,{y,3},{x,0}}.
    {move,{y,0},{y,2}}.
    {trim,1,3}.
    {line,[{location,"artifacts/beam-local/part-2348/return-probe/return_fields.erl",
                     8}]}.
    {call,2,{f,4}}. % resolve/2
    {test_heap,7,1}.
    {put_tuple2,{x,0},
                {list,[{atom,settings},{y,0},{y,1},{y,2},{integer,0},{x,0}]}}.
    {deallocate,3}.
    return.


{function, resolve, 2, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2348/return-probe/return_fields.erl",
                     9}]}.
    {func_info,{atom,return_fields},{atom,resolve},2}.
  {label,4}.
    {test,is_nonempty_list,{f,7},[{x,0}]}.
    {get_list,{x,0},{x,2},{x,0}}.
    {test,is_tagged_tuple,{f,6},[{x,2},2,{atom,d}]}.
    {get_tuple_element,{x,2},1,{x,0}}.
    {test,is_ge,{f,5},[{integer,0},{x,0}]}.
    {move,{atom,false},{x,0}}.
    return.
  {label,5}.
    return.
  {label,6}.
    {call_only,2,{f,4}}. % resolve/2
  {label,7}.
    {test,is_nil,{f,3},[{x,0}]}.
    {move,{x,1},{x,0}}.
    return.


{function, module_info, 0, 9}.
  {label,8}.
    {line,[]}.
    {func_info,{atom,return_fields},{atom,module_info},0}.
  {label,9}.
    {move,{atom,return_fields},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 11}.
  {label,10}.
    {line,[]}.
    {func_info,{atom,return_fields},{atom,module_info},1}.
  {label,11}.
    {move,{x,0},{x,1}}.
    {move,{atom,return_fields},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
