{module, unpack_fields}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{run,1}]}.

{attributes, []}.

{labels, 11}.


{function, run, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2396/next-probe/unpack_fields.erl",
                     3}]}.
    {func_info,{atom,unpack_fields},{atom,run},1}.
  {label,2}.
    {test_heap,{alloc,[{words,0},{floats,0},{funs,1}]},1}.
    {move,{x,0},{x,1}}.
    {make_fun3,{f,8},0,0,{x,0},{list,[]}}.
    {line,[{location,"artifacts/beam-local/part-2396/next-probe/unpack_fields.erl",
                     4}]}.
    {call_ext_only,2,{extfunc,lists,map,2}}.


{function, module_info, 0, 4}.
  {label,3}.
    {line,[]}.
    {func_info,{atom,unpack_fields},{atom,module_info},0}.
  {label,4}.
    {move,{atom,unpack_fields},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 6}.
  {label,5}.
    {line,[]}.
    {func_info,{atom,unpack_fields},{atom,module_info},1}.
  {label,6}.
    {move,{x,0},{x,1}}.
    {move,{atom,unpack_fields},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-run/1-Fold/1-0-', 1, 8}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2396/next-probe/unpack_fields.erl",
                     4}]}.
    {func_info,{atom,unpack_fields},{atom,'-run/1-Fold/1-0-'},1}.
  {label,8}.
    {test,is_map,{f,7},[{x,0}]}.
    {get_map_elements,{f,7},
                      {tr,{x,0},{t_map,any,any}},
                      {list,[{atom,payload},{x,1}]}}.
    {test,is_tuple,{f,10},[{x,1}]}.
    {test,test_arity,{f,10},[{x,1},2]}.
    {get_tuple_element,{x,1},0,{x,2}}.
    {select_val,{x,2},{f,10},{list,[{atom,item},{f,9},{atom,wrap},{f,9}]}}.
  {label,9}.
    {get_tuple_element,{x,1},1,{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2396/next-probe/unpack_fields.erl",
                     5}]}.
    {put_map_exact,{f,0},{x,0},{x,0},2,{list,[{atom,payload},{x,1}]}}.
    {call_only,1,{f,8}}. % '-run/1-Fold/1-0-'/1
  {label,10}.
    {get_map_elements,{f,7},
                      {tr,{x,0},{t_map,any,any}},
                      {list,[{atom,quality},{x,3},{atom,label},{x,2}]}}.
    {move,{x,2},{x,0}}.
    {move,{x,3},{x,2}}.
    {line,[{location,"artifacts/beam-local/part-2396/next-probe/unpack_fields.erl",
                     7}]}.
    {call_ext_only,3,{extfunc,lists,sublist,3}}.
