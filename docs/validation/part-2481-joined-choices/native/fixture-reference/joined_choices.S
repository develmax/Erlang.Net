{module, joined_choices}.  %% version = 0

{exports, [{live,2},{module_info,0},{module_info,1},{run,2}]}.

{attributes, []}.

{labels, 19}.


{function, run, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2481/next-probe/joined_choices.erl",
                     3}]}.
    {func_info,{atom,joined_choices},{atom,run},2}.
  {label,2}.
    {allocate,2,2}.
    {init_yregs,{list,[{y,0},{y,1}]}}.
    {line,[{location,"artifacts/beam-local/part-2481/next-probe/joined_choices.erl",
                     4}]}.
    {call,2,{f,10}}. % setup/2
    {move,{x,0},{y,1}}.
    {line,[{location,"artifacts/beam-local/part-2481/next-probe/joined_choices.erl",
                     5}]}.
    {call,1,{f,12}}. % read_ref/1
    {test,is_eq_exact,{f,3},[{x,0},{integer,11}]}.
    {move,{atom,accepted},{y,0}}.
    {jump,{f,4}}.
  {label,3}.
    {move,{atom,rejected},{y,0}}.
  {label,4}.
    {move,{y,1},{x,0}}.
    {move,{y,0},{y,1}}.
    {trim,1,1}.
    {line,[{location,"artifacts/beam-local/part-2481/next-probe/joined_choices.erl",
                     9}]}.
    {call,1,{f,14}}. % finish/1
    {move,{y,0},{x,0}}.
    {deallocate,1}.
    return.


{function, live, 2, 6}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2481/next-probe/joined_choices.erl",
                     11}]}.
    {func_info,{atom,joined_choices},{atom,live},2}.
  {label,6}.
    {allocate,2,2}.
    {init_yregs,{list,[{y,0},{y,1}]}}.
    {line,[{location,"artifacts/beam-local/part-2481/next-probe/joined_choices.erl",
                     12}]}.
    {call,2,{f,10}}. % setup/2
    {move,{x,0},{y,1}}.
    {line,[{location,"artifacts/beam-local/part-2481/next-probe/joined_choices.erl",
                     13}]}.
    {call,1,{f,12}}. % read_ref/1
    {test,is_eq_exact,{f,7},[{x,0},{integer,11}]}.
    {move,{atom,accepted},{y,0}}.
    {jump,{f,8}}.
  {label,7}.
    {move,{atom,rejected},{y,0}}.
  {label,8}.
    {move,{y,1},{x,1}}.
    {move,{y,0},{y,1}}.
    {trim,1,1}.
    {move,{y,0},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2481/next-probe/joined_choices.erl",
                     14}]}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {move,{y,0},{x,0}}.
    {deallocate,1}.
    return.


{function, setup, 2, 10}.
  {label,9}.
    {line,[{location,"artifacts/beam-local/part-2481/next-probe/joined_choices.erl",
                     16}]}.
    {func_info,{atom,joined_choices},{atom,setup},2}.
  {label,10}.
    {allocate,1,2}.
    {move,{x,0},{y,0}}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {move,{y,0},{x,0}}.
    {deallocate,1}.
    return.


{function, read_ref, 1, 12}.
  {label,11}.
    {line,[{location,"artifacts/beam-local/part-2481/next-probe/joined_choices.erl",
                     17}]}.
    {func_info,{atom,joined_choices},{atom,read_ref},1}.
  {label,12}.
    {bif,get,{f,0},[{x,0}],{x,0}}.
    return.


{function, finish, 1, 14}.
  {label,13}.
    {line,[{location,"artifacts/beam-local/part-2481/next-probe/joined_choices.erl",
                     18}]}.
    {func_info,{atom,joined_choices},{atom,finish},1}.
  {label,14}.
    {call_ext_only,1,{extfunc,erlang,erase,1}}.


{function, module_info, 0, 16}.
  {label,15}.
    {line,[]}.
    {func_info,{atom,joined_choices},{atom,module_info},0}.
  {label,16}.
    {move,{atom,joined_choices},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 18}.
  {label,17}.
    {line,[]}.
    {func_info,{atom,joined_choices},{atom,module_info},1}.
  {label,18}.
    {move,{x,0},{x,1}}.
    {move,{atom,joined_choices},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
