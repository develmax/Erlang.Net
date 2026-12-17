{module, arm_constants}.  %% version = 0

{exports, [{bound,1},
           {emit,2},
           {module_info,0},
           {module_info,1},
           {repeated,0},
           {run,0}]}.

{attributes, []}.

{labels, 17}.


{function, run, 0, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2444/next-probe/arm_constants.erl",
                     3}]}.
    {func_info,{atom,arm_constants},{atom,run},0}.
  {label,2}.
    {allocate,0,0}.
    {move,{atom,arm_constants_unused},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2444/next-probe/arm_constants.erl",
                     4}]}.
    {call_ext,1,{extfunc,erlang,whereis,1}}.
    {test,is_eq_exact,{f,3},[{x,0},{atom,undefined}]}.
    {move,{literal,{first,[item]}},{x,1}}.
    {move,{atom,first},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2444/next-probe/arm_constants.erl",
                     7}]}.
    {call_ext,2,{extfunc,arm_constants,emit,2}}.
    {move,{literal,{last,{first,[item]}}},{x,1}}.
    {move,{atom,second},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2444/next-probe/arm_constants.erl",
                     9}]}.
    {call_ext,2,{extfunc,arm_constants,emit,2}}.
    {move,{atom,done},{x,0}}.
    {deallocate,0}.
    return.
  {label,3}.
    {move,{atom,skip},{x,0}}.
    {deallocate,0}.
    return.


{function, emit, 2, 5}.
  {label,4}.
    {line,[{location,"artifacts/beam-local/part-2444/next-probe/arm_constants.erl",
                     13}]}.
    {func_info,{atom,arm_constants},{atom,emit},2}.
  {label,5}.
    {test_heap,5,2}.
    {bif,get,{f,0},[{atom,events}],{x,2}}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1}]}}.
    {put_list,{x,0},{x,2},{x,1}}.
    {move,{atom,events},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,put,2}}.


{function, bound, 1, 7}.
  {label,6}.
    {line,[{location,"artifacts/beam-local/part-2444/next-probe/arm_constants.erl",
                     14}]}.
    {func_info,{atom,arm_constants},{atom,bound},1}.
  {label,7}.
    {allocate,1,1}.
    {move,{x,0},{y,0}}.
    {move,{atom,arm_constants_unused},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2444/next-probe/arm_constants.erl",
                     15}]}.
    {call_ext,1,{extfunc,erlang,whereis,1}}.
    {test,is_eq_exact,{f,8},[{x,0},{atom,undefined}]}.
    {test,is_eq_exact,{f,9},[{y,0},{literal,{first,[item]}}]}.
    {move,{y,0},{x,1}}.
    {trim,1,0}.
    {move,{atom,first},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2444/next-probe/arm_constants.erl",
                     18}]}.
    {call_ext,2,{extfunc,arm_constants,emit,2}}.
    {move,{atom,done},{x,0}}.
    {deallocate,0}.
    return.
  {label,8}.
    {move,{atom,skip},{x,0}}.
    {deallocate,1}.
    return.
  {label,9}.
    {line,[{location,"artifacts/beam-local/part-2444/next-probe/arm_constants.erl",
                     17}]}.
    {badmatch,{literal,{first,[item]}}}.


{function, repeated, 0, 11}.
  {label,10}.
    {line,[{location,"artifacts/beam-local/part-2444/next-probe/arm_constants.erl",
                     22}]}.
    {func_info,{atom,arm_constants},{atom,repeated},0}.
  {label,11}.
    {allocate,0,0}.
    {move,{atom,arm_constants_unused},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2444/next-probe/arm_constants.erl",
                     23}]}.
    {call_ext,1,{extfunc,erlang,whereis,1}}.
    {test,is_eq_exact,{f,12},[{x,0},{atom,undefined}]}.
    {move,{literal,{first,[item]}},{x,1}}.
    {move,{atom,first},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2444/next-probe/arm_constants.erl",
                     26}]}.
    {call_ext,2,{extfunc,arm_constants,emit,2}}.
    {line,[{location,"artifacts/beam-local/part-2444/next-probe/arm_constants.erl",
                     27}]}.
    {badmatch,{literal,{different,[]}}}.
  {label,12}.
    {move,{atom,skip},{x,0}}.
    {deallocate,0}.
    return.


{function, module_info, 0, 14}.
  {label,13}.
    {line,[]}.
    {func_info,{atom,arm_constants},{atom,module_info},0}.
  {label,14}.
    {move,{atom,arm_constants},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 16}.
  {label,15}.
    {line,[]}.
    {func_info,{atom,arm_constants},{atom,module_info},1}.
  {label,16}.
    {move,{x,0},{x,1}}.
    {move,{atom,arm_constants},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
