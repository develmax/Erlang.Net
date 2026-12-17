{module, offset_argument}.  %% version = 0

{exports, [{escape,0},{module_info,0},{module_info,1},{run,1},{unknown,2}]}.

{attributes, []}.

{labels, 19}.


{function, run, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2464/next-probe/offset_argument.erl",
                     3}]}.
    {func_info,{atom,offset_argument},{atom,run},1}.
  {label,2}.
    {allocate,3,1}.
    {init_yregs,{list,[{y,0},{y,1}]}}.
    {move,{x,0},{y,2}}.
    {move,{integer,4},{x,1}}.
    {call,2,{f,4}}. % add/2
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,3,true,
                                   #{2 => {t_number,any},
                                     3 => {t_number,any}}}}]}}.
    {move,{x,0},{y,1}}.
    {move,{y,2},{x,0}}.
    {move,{integer,7},{x,1}}.
    {call,2,{f,4}}. % add/2
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,3,true,
                                   #{2 => {t_number,any},
                                     3 => {t_number,any}}}}]}}.
    {move,{x,0},{y,0}}.
    {move,{y,2},{x,0}}.
    {move,{integer,5},{x,1}}.
    {call,2,{f,6}}. % sub/2
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,3,true,
                                   #{2 => {t_number,any},
                                     3 => {t_number,any}}}}]}}.
    {swap,{y,2},{x,0}}.
    {move,{integer,9},{x,1}}.
    {call,2,{f,6}}. % sub/2
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,3,true,
                                   #{2 => {t_number,any},
                                     3 => {t_number,any}}}}]}}.
    {test_heap,5,1}.
    {put_tuple2,{x,0},{list,[{y,1},{y,0},{y,2},{x,0}]}}.
    {deallocate,3}.
    return.


{function, add, 2, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2464/next-probe/offset_argument.erl",
                     4}]}.
    {func_info,{atom,offset_argument},{atom,add},2}.
  {label,4}.
    {'%',{var_info,{x,1},[{type,{t_integer,{4,7}}}]}}.
    {gc_bif,'+',{f,0},2,[{tr,{x,1},{t_integer,{4,7}}},{integer,3}],{x,2}}.
    {call_only,3,{f,14}}. % return/3


{function, sub, 2, 6}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2464/next-probe/offset_argument.erl",
                     5}]}.
    {func_info,{atom,offset_argument},{atom,sub},2}.
  {label,6}.
    {'%',{var_info,{x,1},[{type,{t_integer,{5,9}}}]}}.
    {gc_bif,'-',{f,0},2,[{tr,{x,1},{t_integer,{5,9}}},{integer,2}],{x,2}}.
    {call_only,3,{f,14}}. % return/3


{function, unknown, 2, 8}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2464/next-probe/offset_argument.erl",
                     6}]}.
    {func_info,{atom,offset_argument},{atom,unknown},2}.
  {label,8}.
    {gc_bif,'-',{f,0},2,[{x,1},{integer,2}],{x,2}}.
    {call_only,3,{f,14}}. % return/3


{function, escape, 0, 10}.
  {label,9}.
    {line,[{location,"artifacts/beam-local/part-2464/next-probe/offset_argument.erl",
                     7}]}.
    {func_info,{atom,offset_argument},{atom,escape},0}.
  {label,10}.
    {test_heap,{alloc,[{words,0},{floats,0},{funs,1}]},0}.
    {make_fun3,{f,12},0,0,{x,0},{list,[]}}.
    {'%',
        {var_info,
            {x,0},
            [{fun_type,
                 {t_tuple,3,true,
                     #{2 => {t_number,any},3 => {t_number,any}}}}]}}.
    return.


{function, indirect, 2, 12}.
  {label,11}.
    {line,[{location,"artifacts/beam-local/part-2464/next-probe/offset_argument.erl",
                     8}]}.
    {func_info,{atom,offset_argument},{atom,indirect},2}.
  {label,12}.
    {gc_bif,'-',{f,0},2,[{x,1},{integer,2}],{x,2}}.
    {call_only,3,{f,14}}. % return/3


{function, return, 3, 14}.
  {label,13}.
    {line,[{location,"artifacts/beam-local/part-2464/next-probe/offset_argument.erl",
                     9}]}.
    {func_info,{atom,offset_argument},{atom,return},3}.
  {label,14}.
    {'%',{var_info,{x,1},[{type,{t_number,any}}]}}.
    {'%',{var_info,{x,2},[{type,{t_number,any}}]}}.
    {test_heap,4,3}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1},{x,2}]}}.
    return.


{function, module_info, 0, 16}.
  {label,15}.
    {line,[]}.
    {func_info,{atom,offset_argument},{atom,module_info},0}.
  {label,16}.
    {move,{atom,offset_argument},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 18}.
  {label,17}.
    {line,[]}.
    {func_info,{atom,offset_argument},{atom,module_info},1}.
  {label,18}.
    {move,{x,0},{x,1}}.
    {move,{atom,offset_argument},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
