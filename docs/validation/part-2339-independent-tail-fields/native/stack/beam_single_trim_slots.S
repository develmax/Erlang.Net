{module, beam_single_trim_slots}.  %% version = 0

{exports, [{consume,2},
           {lookup,2},
           {module_info,0},
           {module_info,1},
           {pair,2},
           {unpack,2}]}.

{attributes, []}.

{labels, 19}.


{function, consume, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2339/stack/beam_single_trim_slots.erl",
                     6}]}.
    {func_info,{atom,beam_single_trim_slots},{atom,consume},2}.
  {label,2}.
    {test,is_tagged_tuple,{f,1},[{x,1},4,{atom,state}]}.
    {allocate,0,2}.
    {get_tuple_element,{x,1},1,{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2339/stack/beam_single_trim_slots.erl",
                     7}]}.
    {call,1,{f,12}}. % close/1
    {move,{atom,ok},{x,0}}.
    {deallocate,0}.
    return.


{function, pair, 2, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2339/stack/beam_single_trim_slots.erl",
                     10}]}.
    {func_info,{atom,beam_single_trim_slots},{atom,pair},2}.
  {label,4}.
    {test,is_tagged_tuple,{f,3},[{x,0},2,{atom,box}]}.
    {test,is_tagged_tuple,{f,3},[{x,1},2,{atom,box}]}.
    {get_tuple_element,{x,1},1,{x,1}}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {call_only,2,{f,14}}. % combine/2


{function, lookup, 2, 6}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2339/stack/beam_single_trim_slots.erl",
                     13}]}.
    {func_info,{atom,beam_single_trim_slots},{atom,lookup},2}.
  {label,6}.
    {test,is_tagged_tuple,{f,5},[{x,1},2,{atom,box}]}.
    {get_tuple_element,{x,1},1,{x,1}}.
    {test,is_map,{f,8},[{x,1}]}.
    {get_map_elements,{f,7},{tr,{x,1},{t_map,any,any}},{list,[{x,0},{x,0}]}}.
    return.
  {label,7}.
    {move,{literal,#{}},{x,0}}.
    return.
  {label,8}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{atom,badmap},{x,1}]}}.
    {line,[]}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.


{function, unpack, 2, 10}.
  {label,9}.
    {line,[{location,"artifacts/beam-local/part-2339/stack/beam_single_trim_slots.erl",
                     16}]}.
    {func_info,{atom,beam_single_trim_slots},{atom,unpack},2}.
  {label,10}.
    {test,is_tuple,{f,9},[{x,1}]}.
    {test,test_arity,{f,9},[{x,1},2]}.
    {get_tuple_element,{x,1},0,{x,0}}.
    {get_tuple_element,{x,1},1,{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2339/stack/beam_single_trim_slots.erl",
                     17}]}.
    {call_ext_only,2,{extfunc,io_lib,format,2}}.


{function, close, 1, 12}.
  {label,11}.
    {line,[{location,"artifacts/beam-local/part-2339/stack/beam_single_trim_slots.erl",
                     19}]}.
    {func_info,{atom,beam_single_trim_slots},{atom,close},1}.
  {label,12}.
    {move,{x,0},{x,1}}.
    {move,{atom,closed},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,put,2}}.


{function, combine, 2, 14}.
  {label,13}.
    {line,[{location,"artifacts/beam-local/part-2339/stack/beam_single_trim_slots.erl",
                     20}]}.
    {func_info,{atom,beam_single_trim_slots},{atom,combine},2}.
  {label,14}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1}]}}.
    return.


{function, module_info, 0, 16}.
  {label,15}.
    {line,[]}.
    {func_info,{atom,beam_single_trim_slots},{atom,module_info},0}.
  {label,16}.
    {move,{atom,beam_single_trim_slots},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 18}.
  {label,17}.
    {line,[]}.
    {func_info,{atom,beam_single_trim_slots},{atom,module_info},1}.
  {label,18}.
    {move,{x,0},{x,1}}.
    {move,{atom,beam_single_trim_slots},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
