{module, apply_paths}.  %% version = 0

{exports, [{combine,2},
           {guarded,3},
           {module_info,0},
           {module_info,1},
           {read,3},
           {run,3}]}.

{attributes, []}.

{labels, 20}.


{function, run, 3, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2441/next-probe/apply_paths.erl",
                     3}]}.
    {func_info,{atom,apply_paths},{atom,run},3}.
  {label,2}.
    {test,is_nil,{f,3},[{x,1}]}.
    {move,{atom,empty},{x,0}}.
    return.
  {label,3}.
    {test,is_eq_exact,{f,4},[{x,2},{atom,native}]}.
    {line,[{location,"artifacts/beam-local/part-2441/next-probe/apply_paths.erl",
                     4}]}.
    {call_ext_only,2,{extfunc,lists,append,2}}.
  {label,4}.
    {allocate,0,3}.
    {move,{atom,combine},{x,3}}.
    {line,[{location,"artifacts/beam-local/part-2441/next-probe/apply_paths.erl",
                     5}]}.
    {apply_last,2,0}.


{function, read, 3, 6}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2441/next-probe/apply_paths.erl",
                     6}]}.
    {func_info,{atom,apply_paths},{atom,read},3}.
  {label,6}.
    {test,is_nil,{f,7},[{x,1}]}.
    {move,{literal,{ok,[]}},{x,0}}.
    return.
  {label,7}.
    {test,is_eq_exact,{f,8},[{x,2},{atom,reverse}]}.
    {line,[{location,"artifacts/beam-local/part-2441/next-probe/apply_paths.erl",
                     7}]}.
    {call_ext_only,2,{extfunc,lists,reverse,2}}.
  {label,8}.
    {allocate,0,3}.
    {move,{atom,combine},{x,3}}.
    {line,[{location,"artifacts/beam-local/part-2441/next-probe/apply_paths.erl",
                     8}]}.
    {apply_last,2,0}.


{function, combine, 2, 10}.
  {label,9}.
    {line,[{location,"artifacts/beam-local/part-2441/next-probe/apply_paths.erl",
                     9}]}.
    {func_info,{atom,apply_paths},{atom,combine},2}.
  {label,10}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1}]}}.
    return.


{function, guarded, 3, 12}.
  {label,11}.
    {line,[{location,"artifacts/beam-local/part-2441/next-probe/apply_paths.erl",
                     10}]}.
    {func_info,{atom,apply_paths},{atom,guarded},3}.
  {label,12}.
    {allocate,2,3}.
    {move,{x,2},{y,0}}.
    {move,{x,1},{y,1}}.
    {line,[{location,"artifacts/beam-local/part-2441/next-probe/apply_paths.erl",
                     11}]}.
    {call,1,{f,15}}. % save/1
    {test,is_eq_exact,{f,13},[{y,0},{atom,native}]}.
    {move,{y,1},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2441/next-probe/apply_paths.erl",
                     13}]}.
    {call_ext_last,2,{extfunc,lists,append,2},2}.
  {label,13}.
    {move,{y,0},{x,2}}.
    {move,{atom,combine},{x,3}}.
    {move,{y,1},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2441/next-probe/apply_paths.erl",
                     14}]}.
    {apply_last,2,2}.


{function, save, 1, 15}.
  {label,14}.
    {line,[{location,"artifacts/beam-local/part-2441/next-probe/apply_paths.erl",
                     16}]}.
    {func_info,{atom,apply_paths},{atom,save},1}.
  {label,15}.
    {allocate,1,1}.
    {move,{x,0},{y,0}}.
    {move,{x,0},{x,1}}.
    {move,{atom,last},{x,0}}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {move,{y,0},{x,0}}.
    {deallocate,1}.
    return.


{function, module_info, 0, 17}.
  {label,16}.
    {line,[]}.
    {func_info,{atom,apply_paths},{atom,module_info},0}.
  {label,17}.
    {move,{atom,apply_paths},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 19}.
  {label,18}.
    {line,[]}.
    {func_info,{atom,apply_paths},{atom,module_info},1}.
  {label,19}.
    {move,{x,0},{x,1}}.
    {move,{atom,apply_paths},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
