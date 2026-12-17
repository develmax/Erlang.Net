{module, divided_ranges}.  %% version = 0

{exports, [{capture,0},
           {direct,1},
           {module_info,0},
           {module_info,1},
           {run,1},
           {unknown,1}]}.

{attributes, []}.

{labels, 23}.


{function, run, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2466/next-probe/divided_ranges.erl",
                     3}]}.
    {func_info,{atom,divided_ranges},{atom,run},1}.
  {label,2}.
    {line,[{location,"artifacts/beam-local/part-2466/next-probe/divided_ranges.erl",
                     4}]}.
    {gc_bif,'bsr',{f,0},1,[{x,0},{integer,6}],{x,1}}.
    {allocate,3,2}.
    {init_yregs,{list,[{y,0},{y,1},{y,2}]}}.
    {gc_bif,'band',{f,0},2,[{tr,{x,1},{t_integer,any}},{integer,63}],{y,2}}.
    {line,[{location,"artifacts/beam-local/part-2466/next-probe/divided_ranges.erl",
                     5}]}.
    {gc_bif,'band',{f,0},1,[{tr,{x,0},{t_integer,any}},{integer,63}],{y,1}}.
    {line,[{location,"artifacts/beam-local/part-2466/next-probe/divided_ranges.erl",
                     6}]}.
    {gc_bif,'div',{f,0},0,[{tr,{y,2},{t_integer,{0,63}}},{integer,8}],{x,0}}.
    {call,1,{f,4}}. % emit/1
    {'%',{var_info,{x,0},[{type,{t_integer,{40,'+inf'}}}]}}.
    {gc_bif,'rem',{f,0},1,[{tr,{y,2},{t_integer,{0,63}}},{integer,8}],{x,1}}.
    {move,{x,0},{y,2}}.
    {move,{x,1},{x,0}}.
    {call,1,{f,4}}. % emit/1
    {'%',{var_info,{x,0},[{type,{t_integer,{40,'+inf'}}}]}}.
    {gc_bif,'div',{f,0},1,[{tr,{y,1},{t_integer,{0,63}}},{integer,8}],{x,1}}.
    {move,{x,0},{y,0}}.
    {move,{x,1},{x,0}}.
    {call,1,{f,4}}. % emit/1
    {'%',{var_info,{x,0},[{type,{t_integer,{40,'+inf'}}}]}}.
    {gc_bif,'rem',{f,0},1,[{tr,{y,1},{t_integer,{0,63}}},{integer,8}],{x,1}}.
    {move,{x,0},{y,1}}.
    {move,{x,1},{x,0}}.
    {call,1,{f,4}}. % emit/1
    {'%',{var_info,{x,0},[{type,{t_integer,{40,'+inf'}}}]}}.
    {test_heap,8,1}.
    {put_list,{x,0},nil,{x,0}}.
    {put_list,{y,1},{x,0},{x,0}}.
    {put_list,{y,0},{x,0},{x,0}}.
    {put_list,{y,2},{x,0},{x,0}}.
    {deallocate,3}.
    return.


{function, emit, 1, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2466/next-probe/divided_ranges.erl",
                     7}]}.
    {func_info,{atom,divided_ranges},{atom,emit},1}.
  {label,4}.
    {'%',{var_info,{x,0},[{type,{t_integer,{0,7}}}]}}.
    {test,is_ge,{f,5},[{integer,3},{tr,{x,0},{t_integer,{0,7}}}]}.
    {gc_bif,'+',{f,0},1,[{tr,{x,0},{t_integer,{0,3}}},{integer,40}],{x,0}}.
    return.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2466/next-probe/divided_ranges.erl",
                     8}]}.
    {gc_bif,'+',{f,0},1,[{tr,{x,0},{t_integer,{4,7}}},{integer,86}],{x,0}}.
    return.


{function, direct, 1, 7}.
  {label,6}.
    {line,[{location,"artifacts/beam-local/part-2466/next-probe/divided_ranges.erl",
                     9}]}.
    {func_info,{atom,divided_ranges},{atom,direct},1}.
  {label,7}.
    {gc_bif,'band',{f,0},1,[{x,0},{integer,31}],{x,1}}.
    {allocate,1,2}.
    {move,{x,0},{y,0}}.
    {gc_bif,'div',{f,0},2,[{tr,{x,1},{t_integer,{0,31}}},{integer,4}],{x,0}}.
    {call,1,{f,9}}. % alternate/1
    {'%',{var_info,{x,0},[{type,{t_integer,{10,'+inf'}}}]}}.
    {gc_bif,'band',{f,0},1,[{tr,{y,0},{t_integer,any}},{integer,15}],{x,1}}.
    {gc_bif,'rem',{f,0},2,[{tr,{x,1},{t_integer,{0,15}}},{integer,5}],{x,1}}.
    {move,{x,0},{y,0}}.
    {move,{x,1},{x,0}}.
    {call,1,{f,9}}. % alternate/1
    {'%',{var_info,{x,0},[{type,{t_integer,{10,'+inf'}}}]}}.
    {test_heap,4,1}.
    {put_list,{x,0},nil,{x,0}}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.


{function, alternate, 1, 9}.
  {label,8}.
    {line,[{location,"artifacts/beam-local/part-2466/next-probe/divided_ranges.erl",
                     10}]}.
    {func_info,{atom,divided_ranges},{atom,alternate},1}.
  {label,9}.
    {'%',{var_info,{x,0},[{type,{t_integer,{0,7}}}]}}.
    {test,is_ge,{f,10},[{integer,2},{tr,{x,0},{t_integer,{0,7}}}]}.
    {gc_bif,'+',{f,0},1,[{tr,{x,0},{t_integer,{0,2}}},{integer,10}],{x,0}}.
    return.
  {label,10}.
    {line,[{location,"artifacts/beam-local/part-2466/next-probe/divided_ranges.erl",
                     11}]}.
    {gc_bif,'+',{f,0},1,[{tr,{x,0},{t_integer,{3,7}}},{integer,29}],{x,0}}.
    return.


{function, unknown, 1, 12}.
  {label,11}.
    {line,[{location,"artifacts/beam-local/part-2466/next-probe/divided_ranges.erl",
                     12}]}.
    {func_info,{atom,divided_ranges},{atom,unknown},1}.
  {label,12}.
    {test,is_lt,{f,13},[{x,0},{integer,4}]}.
    {gc_bif,'+',{f,0},1,[{tr,{x,0},{t_number,{'-inf',4}}},{integer,40}],{x,0}}.
    return.
  {label,13}.
    {line,[{location,"artifacts/beam-local/part-2466/next-probe/divided_ranges.erl",
                     13}]}.
    {gc_bif,'-',
            {f,0},
            1,
            [{tr,{x,0},
                 {t_union,{t_atom,any},
                          {t_list,any,any},
                          {t_number,{4,'+inf'}},
                          {t_tuple,0,false,#{}},
                          {t_record,nil,#{}},
                          other}},
             {integer,4}],
            {x,0}}.
    {gc_bif,'+',{f,0},1,[{tr,{x,0},{t_number,{0,'+inf'}}},{integer,90}],{x,0}}.
    return.


{function, capture, 0, 15}.
  {label,14}.
    {line,[{location,"artifacts/beam-local/part-2466/next-probe/divided_ranges.erl",
                     14}]}.
    {func_info,{atom,divided_ranges},{atom,capture},0}.
  {label,15}.
    {test_heap,{alloc,[{words,0},{floats,0},{funs,1}]},0}.
    {make_fun3,{f,17},0,0,{x,0},{list,[]}}.
    {'%',{var_info,{x,0},[{fun_type,{t_number,any}}]}}.
    return.


{function, escape, 1, 17}.
  {label,16}.
    {line,[{location,"artifacts/beam-local/part-2466/next-probe/divided_ranges.erl",
                     15}]}.
    {func_info,{atom,divided_ranges},{atom,escape},1}.
  {label,17}.
    {test,is_lt,{f,18},[{x,0},{integer,4}]}.
    {gc_bif,'+',{f,0},1,[{tr,{x,0},{t_number,{'-inf',4}}},{integer,40}],{x,0}}.
    return.
  {label,18}.
    {line,[{location,"artifacts/beam-local/part-2466/next-probe/divided_ranges.erl",
                     16}]}.
    {gc_bif,'-',
            {f,0},
            1,
            [{tr,{x,0},
                 {t_union,{t_atom,any},
                          {t_list,any,any},
                          {t_number,{4,'+inf'}},
                          {t_tuple,0,false,#{}},
                          {t_record,nil,#{}},
                          other}},
             {integer,4}],
            {x,0}}.
    {gc_bif,'+',{f,0},1,[{tr,{x,0},{t_number,{0,'+inf'}}},{integer,90}],{x,0}}.
    return.


{function, module_info, 0, 20}.
  {label,19}.
    {line,[]}.
    {func_info,{atom,divided_ranges},{atom,module_info},0}.
  {label,20}.
    {move,{atom,divided_ranges},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 22}.
  {label,21}.
    {line,[]}.
    {func_info,{atom,divided_ranges},{atom,module_info},1}.
  {label,22}.
    {move,{x,0},{x,1}}.
    {move,{atom,divided_ranges},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
