{module, guarded_codes}.  %% version = 0

{exports, [{module_info,0},
           {module_info,1},
           {open,1},
           {parse,1},
           {run,1},
           {short,1}]}.

{attributes, []}.

{labels, 39}.


{function, run, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2465/next-probe/guarded_codes.erl",
                     3}]}.
    {func_info,{atom,guarded_codes},{atom,run},1}.
  {label,2}.
    {select_val,{x,0},
                {f,6},
                {list,[{atom,blue},
                       {f,5},
                       {atom,green},
                       {f,4},
                       {atom,red},
                       {f,3}]}}.
  {label,3}.
    {move,{integer,1},{x,0}}.
    return.
  {label,4}.
    {move,{integer,3},{x,0}}.
    return.
  {label,5}.
    {move,{integer,2},{x,0}}.
    return.
  {label,6}.
    {test,is_integer,{f,7},[{x,0}]}.
    {test,is_ge,{f,7},[{tr,{x,0},{t_integer,any}},{integer,0}]}.
    {test,is_ge,{f,7},[{integer,255},{tr,{x,0},{t_integer,{0,'+inf'}}}]}.
    return.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2465/next-probe/guarded_codes.erl",
                     4}]}.
    {case_end,{x,0}}.


{function, parse, 1, 9}.
  {label,8}.
    {line,[{location,"artifacts/beam-local/part-2465/next-probe/guarded_codes.erl",
                     10}]}.
    {func_info,{atom,guarded_codes},{atom,parse},1}.
  {label,9}.
    {'%',{var_info,{x,0},[accepts_match_context]}}.
    {test,bs_start_match3,{f,11},1,[{x,0}],{x,0}}.
    {bs_match,{f,11},
              {x,0},
              {commands,[{ensure_at_least,16,8},
                         {'=:=',nil,8,9},
                         {integer,1,{literal,[]},8,1,{x,1}},
                         {get_tail,2,8,{x,0}}]}}.
    {test,is_eq_exact,
          {f,10},
          [{tr,{x,0},{t_bitstring,8,false}},{literal,<<>>}]}.
    {move,{x,1},{x,0}}.
    {call_only,1,{f,13}}. % decode/1
  {label,10}.
    {move,{atom,trailing},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2465/next-probe/guarded_codes.erl",
                     15}]}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.
  {label,11}.
    {move,{atom,invalid},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2465/next-probe/guarded_codes.erl",
                     17}]}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.


{function, decode, 1, 13}.
  {label,12}.
    {line,[{location,"artifacts/beam-local/part-2465/next-probe/guarded_codes.erl",
                     19}]}.
    {func_info,{atom,guarded_codes},{atom,decode},1}.
  {label,13}.
    {'%',{var_info,{x,0},[{type,{t_integer,{0,255}}}]}}.
    {select_val,{tr,{x,0},{t_integer,{0,255}}},
                {f,17},
                {list,[{integer,1},
                       {f,16},
                       {integer,2},
                       {f,15},
                       {integer,3},
                       {f,14}]}}.
  {label,14}.
    {move,{atom,green},{x,0}}.
    return.
  {label,15}.
    {move,{atom,blue},{x,0}}.
    return.
  {label,16}.
    {move,{atom,red},{x,0}}.
    return.
  {label,17}.
    return.


{function, open, 1, 19}.
  {label,18}.
    {line,[{location,"artifacts/beam-local/part-2465/next-probe/guarded_codes.erl",
                     27}]}.
    {func_info,{atom,guarded_codes},{atom,open},1}.
  {label,19}.
    {select_val,{x,0},
                {f,23},
                {list,[{integer,1},
                       {f,22},
                       {integer,2},
                       {f,21},
                       {integer,3},
                       {f,20}]}}.
  {label,20}.
    {move,{atom,green},{x,0}}.
    return.
  {label,21}.
    {move,{atom,blue},{x,0}}.
    return.
  {label,22}.
    {move,{atom,red},{x,0}}.
    return.
  {label,23}.
    {test,is_integer,{f,24},[{x,0}]}.
    {test,is_ge,{f,24},[{tr,{x,0},{t_integer,any}},{integer,0}]}.
    {test,is_ge,{f,24},[{integer,255},{tr,{x,0},{t_integer,{0,'+inf'}}}]}.
    return.
  {label,24}.
    {move,{atom,invalid},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2465/next-probe/guarded_codes.erl",
                     33}]}.
    {call_ext_only,1,{extfunc,erlang,throw,1}}.


{function, short, 1, 26}.
  {label,25}.
    {line,[{location,"artifacts/beam-local/part-2465/next-probe/guarded_codes.erl",
                     35}]}.
    {func_info,{atom,guarded_codes},{atom,short},1}.
  {label,26}.
    {'%',{var_info,{x,0},[accepts_match_context]}}.
    {test,bs_start_match3,{f,25},1,[{x,0}],{x,1}}.
    {bs_get_position,{x,1},{x,0},2}.
    {bs_match,{f,27},
              {x,1},
              {commands,[{ensure_exactly,12},
                         {integer,2,{literal,[]},12,1,{x,2}}]}}.
    {move,{x,2},{x,0}}.
    {call_only,1,{f,29}}. % limited/1
  {label,27}.
    {bs_set_position,{x,1},{x,0}}.
    {bs_get_tail,{x,1},{x,0},2}.
    {jump,{f,25}}.


{function, limited, 1, 29}.
  {label,28}.
    {line,[{location,"artifacts/beam-local/part-2465/next-probe/guarded_codes.erl",
                     36}]}.
    {func_info,{atom,guarded_codes},{atom,limited},1}.
  {label,29}.
    {'%',{var_info,{x,0},[{type,{t_integer,{0,4095}}}]}}.
    {select_val,{tr,{x,0},{t_integer,{0,4095}}},
                {f,33},
                {list,[{integer,1},
                       {f,32},
                       {integer,2},
                       {f,31},
                       {integer,3},
                       {f,30}]}}.
  {label,30}.
    {move,{atom,green},{x,0}}.
    return.
  {label,31}.
    {move,{atom,blue},{x,0}}.
    return.
  {label,32}.
    {move,{atom,red},{x,0}}.
    return.
  {label,33}.
    {test,is_ge,{f,34},[{integer,255},{tr,{x,0},{t_integer,{0,4095}}}]}.
    return.
  {label,34}.
    {move,{atom,invalid},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2465/next-probe/guarded_codes.erl",
                     42}]}.
    {call_ext_only,1,{extfunc,erlang,throw,1}}.


{function, module_info, 0, 36}.
  {label,35}.
    {line,[]}.
    {func_info,{atom,guarded_codes},{atom,module_info},0}.
  {label,36}.
    {move,{atom,guarded_codes},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 38}.
  {label,37}.
    {line,[]}.
    {func_info,{atom,guarded_codes},{atom,module_info},1}.
  {label,38}.
    {move,{x,0},{x,1}}.
    {move,{atom,guarded_codes},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
