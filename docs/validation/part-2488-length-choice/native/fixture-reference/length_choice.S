{module, length_choice}.  %% version = 0

{exports, [{append,1},{module_info,0},{module_info,1},{other,1},{run,1}]}.

{attributes, []}.

{labels, 16}.


{function, run, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2487/length-probe/length_choice.erl",
                     3}]}.
    {func_info,{atom,length_choice},{atom,run},1}.
  {label,2}.
    {allocate,0,1}.
    {line,[{location,"artifacts/beam-local/part-2487/length-probe/length_choice.erl",
                     4}]}.
    {call,1,{f,11}}. % value/1
    {gc_bif,length,{f,3},1,[{x,0}],{x,1}}.
    {test,is_ge,
          {f,3},
          [{tr,{x,1},{t_integer,{0,288230376151711743}}},{integer,4}]}.
    {move,{integer,3},{x,2}}.
    {move,{integer,1},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2487/length-probe/length_choice.erl",
                     6}]}.
    {call_ext,3,{extfunc,lists,sublist,3}}.
    {move,{literal,[more]},{x,1}}.
    {call_ext_last,2,{extfunc,erlang,'++',2},0}.
  {label,3}.
    {deallocate,0}.
    return.


{function, append, 1, 5}.
  {label,4}.
    {line,[{location,"artifacts/beam-local/part-2487/length-probe/length_choice.erl",
                     9}]}.
    {func_info,{atom,length_choice},{atom,append},1}.
  {label,5}.
    {allocate,0,1}.
    {line,[{location,"artifacts/beam-local/part-2487/length-probe/length_choice.erl",
                     10}]}.
    {call,1,{f,11}}. % value/1
    {move,{literal,[tail]},{x,1}}.
    {call_ext,2,{extfunc,erlang,'++',2}}.
    {line,[{location,"artifacts/beam-local/part-2487/length-probe/length_choice.erl",
                     11}]}.
    {gc_bif,length,{f,0},1,[{tr,{x,0},{t_list,any,nil}}],{x,1}}.
    {test,is_ge,
          {f,6},
          [{tr,{x,1},{t_integer,{0,288230376151711743}}},{integer,4}]}.
    {move,{integer,3},{x,2}}.
    {move,{integer,1},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2487/length-probe/length_choice.erl",
                     12}]}.
    {call_ext,3,{extfunc,lists,sublist,3}}.
    {move,{literal,[more]},{x,1}}.
    {call_ext_last,2,{extfunc,erlang,'++',2},0}.
  {label,6}.
    {deallocate,0}.
    return.


{function, other, 1, 8}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2487/length-probe/length_choice.erl",
                     15}]}.
    {func_info,{atom,length_choice},{atom,other},1}.
  {label,8}.
    {allocate,0,1}.
    {line,[{location,"artifacts/beam-local/part-2487/length-probe/length_choice.erl",
                     16}]}.
    {call,1,{f,11}}. % value/1
    {gc_bif,length,{f,9},1,[{x,0}],{x,0}}.
    {test,is_ge,
          {f,9},
          [{tr,{x,0},{t_integer,{0,288230376151711743}}},{integer,5}]}.
    {move,{literal,[long]},{x,0}}.
    {deallocate,0}.
    return.
  {label,9}.
    {move,{literal,[short]},{x,0}}.
    {deallocate,0}.
    return.


{function, value, 1, 11}.
  {label,10}.
    {line,[{location,"artifacts/beam-local/part-2487/length-probe/length_choice.erl",
                     18}]}.
    {func_info,{atom,length_choice},{atom,value},1}.
  {label,11}.
    {bif,get,{f,0},[{x,0}],{x,0}}.
    return.


{function, module_info, 0, 13}.
  {label,12}.
    {line,[]}.
    {func_info,{atom,length_choice},{atom,module_info},0}.
  {label,13}.
    {move,{atom,length_choice},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 15}.
  {label,14}.
    {line,[]}.
    {func_info,{atom,length_choice},{atom,module_info},1}.
  {label,15}.
    {move,{x,0},{x,1}}.
    {move,{atom,length_choice},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
