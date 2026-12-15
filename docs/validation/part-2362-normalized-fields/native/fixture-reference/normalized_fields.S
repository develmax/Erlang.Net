{module, normalized_fields}.  %% version = 0

{exports, [{blocked,2},{module_info,0},{module_info,1},{plain,1},{run,2}]}.

{attributes, []}.

{labels, 31}.


{function, plain, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2362/normalized_fields.erl",
                     5}]}.
    {func_info,{atom,normalized_fields},{atom,plain},1}.
  {label,2}.
    {test,is_integer,{f,3},[{x,0}]}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,red},{x,0}]}}.
    {call_only,1,{f,2}}. % plain/1
  {label,3}.
    {test,is_tuple,{f,7},[{x,0}]}.
    {test,test_arity,{f,11},[{x,0},2]}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {select_val,{x,1},
                {f,11},
                {list,[{atom,blue},
                       {f,6},
                       {atom,green},
                       {f,5},
                       {atom,red},
                       {f,4}]}}.
  {label,4}.
    {test,is_integer,{f,11},[{x,0}]}.
    {test_heap,4,1}.
    {put_tuple2,{x,0},{list,[{atom,ready},{x,0},{integer,2}]}}.
    return.
  {label,5}.
    {test,is_integer,{f,11},[{x,0}]}.
    {test_heap,4,1}.
    {put_tuple2,{x,0},{list,[{atom,ready},{x,0},{integer,9}]}}.
    return.
  {label,6}.
    {test,is_integer,{f,11},[{x,0}]}.
    {test_heap,4,1}.
    {put_tuple2,{x,0},{list,[{atom,ready},{x,0},{integer,7}]}}.
    return.
  {label,7}.
    {select_val,{x,0},
                {f,11},
                {list,[{atom,blue},
                       {f,10},
                       {atom,green},
                       {f,9},
                       {atom,red},
                       {f,8}]}}.
  {label,8}.
    {move,{literal,{red,3}},{x,0}}.
    {call_only,1,{f,2}}. % plain/1
  {label,9}.
    {move,{literal,{green,2}},{x,0}}.
    {call_only,1,{f,2}}. % plain/1
  {label,10}.
    {move,{literal,{blue,1}},{x,0}}.
    {call_only,1,{f,2}}. % plain/1
  {label,11}.
    {move,{literal,{bad,unknown}},{x,0}}.
    return.


{function, run, 2, 13}.
  {label,12}.
    {line,[{location,"artifacts/beam-local/part-2362/normalized_fields.erl",
                     13}]}.
    {func_info,{atom,normalized_fields},{atom,run},2}.
  {label,13}.
    {test,is_tagged_tuple,{f,12},[{x,0},3,{atom,carrier}]}.
    {get_tuple_element,{x,0},1,{x,2}}.
    {get_tuple_element,{x,0},2,{x,3}}.
    {test,is_eq_exact,{f,12},[{x,2},{atom,selected}]}.
    {allocate,1,4}.
    {move,{x,3},{y,0}}.
    {move,{x,1},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2362/normalized_fields.erl",
                     14}]}.
    {call,1,{f,2}}. % plain/1
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_union,none,none,none,
                     [{{2,{t_atom,[bad]}},
                       {t_tuple,2,true,
                           #{1 => {t_atom,[bad]},2 => {t_atom,[unknown]}}}},
                      {{3,{t_atom,[ready]}},
                       {t_tuple,3,true,
                           #{1 => {t_atom,[ready]},
                             2 => {t_integer,any},
                             3 => {t_integer,{2,9}}}}}],
                     none,none}}]}}.
    {test,test_arity,{f,15},[{x,0},3]}.
    {get_tuple_element,{x,0},1,{x,1}}.
    {test,is_ge,{f,14},[{tr,{x,1},{t_integer,any}},{integer,-128}]}.
    {test,is_ge,{f,14},[{integer,127},{tr,{x,1},{t_integer,{-128,'+inf'}}}]}.
    {get_tuple_element,{x,0},2,{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2362/normalized_fields.erl",
                     15}]}.
    {bs_create_bin,{f,0},
                   0,2,8,
                   {x,1},
                   {list,[{atom,string},
                          0,8,nil,
                          {string,<<1>>},
                          {integer,1},
                          {atom,integer},
                          2,1,nil,
                          {tr,{x,1},{t_integer,{-128,127}}},
                          {integer,8},
                          {atom,integer},
                          3,1,nil,
                          {tr,{x,0},{t_integer,{2,9}}},
                          {integer,8}]}}.
    {move,{y,0},{x,0}}.
    {call_last,2,{f,26},1}. % deliver/2
  {label,14}.
    {move,{atom,outside},{x,0}}.
    {deallocate,1}.
    return.
  {label,15}.
    {deallocate,1}.
    return.


{function, blocked, 2, 17}.
  {label,16}.
    {line,[{location,"artifacts/beam-local/part-2362/normalized_fields.erl",
                     19}]}.
    {func_info,{atom,normalized_fields},{atom,blocked},2}.
  {label,17}.
    {test,is_tagged_tuple,{f,16},[{x,0},3,{atom,carrier}]}.
    {get_tuple_element,{x,0},1,{x,2}}.
    {get_tuple_element,{x,0},2,{x,3}}.
    {test,is_eq_exact,{f,16},[{x,2},{atom,selected}]}.
    {allocate,1,4}.
    {move,{x,3},{y,0}}.
    {move,{x,1},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2362/normalized_fields.erl",
                     20}]}.
    {call,1,{f,21}}. % reject/1
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_union,none,none,none,
                     [{{3,{t_atom,[other]}},
                       {t_tuple,3,true,
                           #{1 => {t_atom,[other]},
                             2 => {t_integer,{1,1}},
                             3 => {t_integer,{2,2}}}}},
                      {{3,{t_atom,[ready]}},
                       {t_tuple,3,true,
                           #{1 => {t_atom,[ready]},
                             2 =>
                                 {t_union,
                                     {t_atom,[wrong]},
                                     none,
                                     {t_integer,{1,1}},
                                     none,none,none},
                             3 => {t_integer,{1,2}}}}}],
                     none,none}}]}}.
    {test,is_tagged_tuple,
        {f,19},
        [{tr,{x,0},
             {t_union,none,none,none,
                 [{{3,{t_atom,[other]}},
                   {t_tuple,3,true,
                       #{1 => {t_atom,[other]},
                         2 => {t_integer,{1,1}},
                         3 => {t_integer,{2,2}}}}},
                  {{3,{t_atom,[ready]}},
                   {t_tuple,3,true,
                       #{1 => {t_atom,[ready]},
                         2 =>
                             {t_union,
                                 {t_atom,[wrong]},
                                 none,
                                 {t_integer,{1,1}},
                                 none,none,none},
                         3 => {t_integer,{1,2}}}}}],
                 none,none}},
         3,
         {atom,ready}]}.
    {get_tuple_element,{x,0},1,{x,1}}.
    {test,is_integer,
          {f,18},
          [{tr,{x,1},
               {t_union,{t_atom,[wrong]},
                        none,
                        {t_integer,{1,1}},
                        none,none,none}}]}.
    {get_tuple_element,{x,0},2,{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2362/normalized_fields.erl",
                     21}]}.
    {bs_create_bin,{f,0},
                   0,1,8,
                   {x,1},
                   {list,[{atom,string},
                          0,8,nil,
                          {string,<<1,1>>},
                          {integer,2},
                          {atom,integer},
                          3,1,nil,
                          {tr,{x,0},{t_integer,{1,2}}},
                          {integer,8}]}}.
    {move,{y,0},{x,0}}.
    {call_last,2,{f,26},1}. % deliver/2
  {label,18}.
    {move,{atom,outside},{x,0}}.
    {deallocate,1}.
    return.
  {label,19}.
    {deallocate,1}.
    return.


{function, reject, 1, 21}.
  {label,20}.
    {line,[{location,"artifacts/beam-local/part-2362/normalized_fields.erl",
                     25}]}.
    {func_info,{atom,normalized_fields},{atom,reject},1}.
  {label,21}.
    {select_val,{x,0},{f,24},{list,[{atom,a},{f,23},{atom,b},{f,22}]}}.
  {label,22}.
    {move,{literal,{other,1,2}},{x,0}}.
    return.
  {label,23}.
    {move,{literal,{ready,1,2}},{x,0}}.
    return.
  {label,24}.
    {move,{literal,{ready,wrong,1}},{x,0}}.
    return.


{function, deliver, 2, 26}.
  {label,25}.
    {line,[{location,"artifacts/beam-local/part-2362/normalized_fields.erl",
                     28}]}.
    {func_info,{atom,normalized_fields},{atom,deliver},2}.
  {label,26}.
    {'%',{var_info,{x,1},[{type,{t_bitstring,8,false}}]}}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1}]}}.
    return.


{function, module_info, 0, 28}.
  {label,27}.
    {line,[]}.
    {func_info,{atom,normalized_fields},{atom,module_info},0}.
  {label,28}.
    {move,{atom,normalized_fields},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 30}.
  {label,29}.
    {line,[]}.
    {func_info,{atom,normalized_fields},{atom,module_info},1}.
  {label,30}.
    {move,{x,0},{x,1}}.
    {move,{atom,normalized_fields},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
