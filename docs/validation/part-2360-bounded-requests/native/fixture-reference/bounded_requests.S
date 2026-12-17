{module, bounded_requests}.  %% version = 0

{exports, [{fetch,3},{get,1},{module_info,0},{module_info,1},{store,3}]}.

{attributes, []}.

{labels, 27}.


{function, store, 3, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2360/bounded_requests.erl",
                     6}]}.
    {func_info,{atom,bounded_requests},{atom,store},3}.
  {label,2}.
    {test,is_tagged_tuple,{f,1},[{x,0},3,{atom,req}]}.
    {get_tuple_element,{x,0},1,{x,3}}.
    {test,is_eq_exact,{f,1},[{x,3},{atom,key}]}.
    {test,is_integer,{f,5},[{x,1}]}.
    {test,is_ge,{f,4},[{tr,{x,1},{t_integer,any}},{integer,-128}]}.
    {test,is_ge,{f,4},[{integer,127},{tr,{x,1},{t_integer,{-128,'+inf'}}}]}.
    {line,[{location,"artifacts/beam-local/part-2360/bounded_requests.erl",
                     8}]}.
    {bs_create_bin,{f,0},
                   0,3,16,
                   {x,1},
                   {list,[{atom,string},
                          0,8,nil,
                          {string,<<1>>},
                          {integer,1},
                          {atom,integer},
                          2,1,nil,
                          {tr,{x,1},{t_integer,{-128,127}}},
                          {integer,8}]}}.
    {allocate_heap,0,2,3}.
    {put_list,{x,1},{x,2},{x,1}}.
    {get_tuple_element,{x,0},2,{x,0}}.
    {call,2,{f,17}}. % ask/2
    {'%',
     {var_info,
      {x,0},
      [{type,
        {t_union,
         {t_atom,[miss]},
         none,none,
         [{{2,{t_atom,[error]}},
           {t_tuple,2,true,#{1 => {t_atom,[error]},2 => {t_atom,[bad]}}}},
          {{2,{t_atom,[ok]}},
           {t_tuple,2,true,
            #{1 => {t_atom,[ok]},
              2 =>
               {t_union,none,nil,none,
                [{{2,{t_integer,{0,0}}},
                  {t_tuple,2,true,
                   #{1 => {t_integer,{0,0}},2 => {t_atom,[ts]}}}},
                 {{2,{t_integer,{1,1}}},
                  {t_tuple,2,true,
                   #{1 => {t_integer,{1,1}},2 => {t_atom,[y]}}}}],
                none,none}}}}],
         none,none}}]}}.
    {test,is_tagged_tuple,
        {f,3},
        [{tr,{x,0},
             {t_union,
                 {t_atom,[miss]},
                 none,none,
                 [{{2,{t_atom,[error]}},
                   {t_tuple,2,true,
                       #{1 => {t_atom,[error]},2 => {t_atom,[bad]}}}},
                  {{2,{t_atom,[ok]}},
                   {t_tuple,2,true,
                       #{1 => {t_atom,[ok]},
                         2 =>
                             {t_union,none,nil,none,
                                 [{{2,{t_integer,{0,0}}},
                                   {t_tuple,2,true,
                                       #{1 => {t_integer,{0,0}},
                                         2 => {t_atom,[ts]}}}},
                                  {{2,{t_integer,{1,1}}},
                                   {t_tuple,2,true,
                                       #{1 => {t_integer,{1,1}},
                                         2 => {t_atom,[y]}}}}],
                                 none,none}}}}],
                 none,none}},
         2,
         {atom,ok}]}.
    {move,{atom,stored},{x,0}}.
    {deallocate,0}.
    return.
  {label,3}.
    {deallocate,0}.
    return.
  {label,4}.
    {move,{atom,range},{x,0}}.
    return.
  {label,5}.
    {move,{atom,invalid},{x,0}}.
    return.


{function, fetch, 3, 7}.
  {label,6}.
    {line,[{location,"artifacts/beam-local/part-2360/bounded_requests.erl",
                     15}]}.
    {func_info,{atom,bounded_requests},{atom,fetch},3}.
  {label,7}.
    {test,is_tagged_tuple,{f,6},[{x,0},3,{atom,req}]}.
    {get_tuple_element,{x,0},1,{x,3}}.
    {test,is_eq_exact,{f,6},[{x,3},{atom,key}]}.
    {test,is_integer,{f,11},[{x,1}]}.
    {test,is_integer,{f,11},[{x,2}]}.
    {test,is_ge,{f,11},[{tr,{x,2},{t_integer,any}},{integer,0}]}.
    {test,is_ge,{f,10},[{tr,{x,1},{t_integer,any}},{integer,-128}]}.
    {test,is_ge,{f,10},[{integer,127},{tr,{x,1},{t_integer,{-128,'+inf'}}}]}.
    {test,is_ge,{f,10},[{integer,127},{tr,{x,2},{t_integer,{0,'+inf'}}}]}.
    {line,[{location,"artifacts/beam-local/part-2360/bounded_requests.erl",
                     17}]}.
    {bs_create_bin,{f,0},
                   0,3,8,
                   {x,1},
                   {list,[{atom,string},
                          0,8,nil,
                          {string,<<2>>},
                          {integer,1},
                          {atom,integer},
                          2,1,nil,
                          {tr,{x,1},{t_integer,{-128,127}}},
                          {integer,8},
                          {atom,integer},
                          3,1,nil,
                          {tr,{x,2},{t_integer,{0,127}}},
                          {integer,8}]}}.
    {allocate,1,3}.
    {move,{x,2},{y,0}}.
    {get_tuple_element,{x,0},2,{x,0}}.
    {call,2,{f,17}}. % ask/2
    {'%',
     {var_info,
      {x,0},
      [{type,
        {t_union,
         {t_atom,[miss]},
         none,none,
         [{{2,{t_atom,[error]}},
           {t_tuple,2,true,#{1 => {t_atom,[error]},2 => {t_atom,[bad]}}}},
          {{2,{t_atom,[ok]}},
           {t_tuple,2,true,
            #{1 => {t_atom,[ok]},
              2 =>
               {t_union,none,nil,none,
                [{{2,{t_integer,{0,0}}},
                  {t_tuple,2,true,
                   #{1 => {t_integer,{0,0}},2 => {t_atom,[ts]}}}},
                 {{2,{t_integer,{1,1}}},
                  {t_tuple,2,true,
                   #{1 => {t_integer,{1,1}},2 => {t_atom,[y]}}}}],
                none,none}}}}],
         none,none}}]}}.
    {test,is_tagged_tuple,
        {f,9},
        [{tr,{x,0},
             {t_union,
                 {t_atom,[miss]},
                 none,none,
                 [{{2,{t_atom,[error]}},
                   {t_tuple,2,true,
                       #{1 => {t_atom,[error]},2 => {t_atom,[bad]}}}},
                  {{2,{t_atom,[ok]}},
                   {t_tuple,2,true,
                       #{1 => {t_atom,[ok]},
                         2 =>
                             {t_union,none,nil,none,
                                 [{{2,{t_integer,{0,0}}},
                                   {t_tuple,2,true,
                                       #{1 => {t_integer,{0,0}},
                                         2 => {t_atom,[ts]}}}},
                                  {{2,{t_integer,{1,1}}},
                                   {t_tuple,2,true,
                                       #{1 => {t_integer,{1,1}},
                                         2 => {t_atom,[y]}}}}],
                                 none,none}}}}],
                 none,none}},
         2,
         {atom,ok}]}.
    {get_tuple_element,{x,0},1,{x,1}}.
    {test,is_tuple,
          {f,9},
          [{tr,{x,1},
               {t_union,none,nil,none,
                        [{{2,{t_integer,{0,0}}},
                          {t_tuple,2,true,
                                   #{1 => {t_integer,{0,0}},
                                     2 => {t_atom,[ts]}}}},
                         {{2,{t_integer,{1,1}}},
                          {t_tuple,2,true,
                                   #{1 => {t_integer,{1,1}},
                                     2 => {t_atom,[y]}}}}],
                        none,none}}]}.
    {get_tuple_element,{x,1},0,{x,0}}.
    {test,is_eq_exact,{f,8},[{tr,{x,0},{t_integer,{0,1}}},{integer,0}]}.
    {test,is_ne_exact,{f,8},[{tr,{y,0},{t_integer,{0,127}}},{integer,0}]}.
    {move,{atom,empty},{x,0}}.
    {deallocate,1}.
    return.
  {label,8}.
    {test_heap,3,2}.
    {get_tuple_element,{x,1},1,{x,0}}.
    {put_tuple2,{x,0},{list,[{atom,data},{x,0}]}}.
    {deallocate,1}.
    return.
  {label,9}.
    {deallocate,1}.
    return.
  {label,10}.
    {move,{atom,range},{x,0}}.
    return.
  {label,11}.
    {move,{atom,invalid},{x,0}}.
    return.


{function, get, 1, 13}.
  {label,12}.
    {line,[{location,"artifacts/beam-local/part-2360/bounded_requests.erl",
                     25}]}.
    {func_info,{atom,bounded_requests},{atom,get},1}.
  {label,13}.
    {test,is_tagged_tuple,{f,12},[{x,0},3,{atom,req}]}.
    {get_tuple_element,{x,0},1,{x,1}}.
    {test,is_eq_exact,{f,15},[{x,1},{atom,key}]}.
    {allocate,0,1}.
    {get_tuple_element,{x,0},2,{x,0}}.
    {move,{literal,[3]},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2360/bounded_requests.erl",
                     26}]}.
    {call,2,{f,17}}. % ask/2
    {'%',
     {var_info,
      {x,0},
      [{type,
        {t_union,
         {t_atom,[miss]},
         none,none,
         [{{2,{t_atom,[error]}},
           {t_tuple,2,true,#{1 => {t_atom,[error]},2 => {t_atom,[bad]}}}},
          {{2,{t_atom,[ok]}},
           {t_tuple,2,true,
            #{1 => {t_atom,[ok]},
              2 =>
               {t_union,none,nil,none,
                [{{2,{t_integer,{0,0}}},
                  {t_tuple,2,true,
                   #{1 => {t_integer,{0,0}},2 => {t_atom,[ts]}}}},
                 {{2,{t_integer,{1,1}}},
                  {t_tuple,2,true,
                   #{1 => {t_integer,{1,1}},2 => {t_atom,[y]}}}}],
                none,none}}}}],
         none,none}}]}}.
    {test,is_tagged_tuple,
        {f,14},
        [{tr,{x,0},
             {t_union,
                 {t_atom,[miss]},
                 none,none,
                 [{{2,{t_atom,[error]}},
                   {t_tuple,2,true,
                       #{1 => {t_atom,[error]},2 => {t_atom,[bad]}}}},
                  {{2,{t_atom,[ok]}},
                   {t_tuple,2,true,
                       #{1 => {t_atom,[ok]},
                         2 =>
                             {t_union,none,nil,none,
                                 [{{2,{t_integer,{0,0}}},
                                   {t_tuple,2,true,
                                       #{1 => {t_integer,{0,0}},
                                         2 => {t_atom,[ts]}}}},
                                  {{2,{t_integer,{1,1}}},
                                   {t_tuple,2,true,
                                       #{1 => {t_integer,{1,1}},
                                         2 => {t_atom,[y]}}}}],
                                 none,none}}}}],
                 none,none}},
         2,
         {atom,ok}]}.
    {get_tuple_element,{x,0},1,{x,1}}.
    {test,is_tuple,
          {f,14},
          [{tr,{x,1},
               {t_union,none,nil,none,
                        [{{2,{t_integer,{0,0}}},
                          {t_tuple,2,true,
                                   #{1 => {t_integer,{0,0}},
                                     2 => {t_atom,[ts]}}}},
                         {{2,{t_integer,{1,1}}},
                          {t_tuple,2,true,
                                   #{1 => {t_integer,{1,1}},
                                     2 => {t_atom,[y]}}}}],
                        none,none}}]}.
    {test_heap,3,2}.
    {get_tuple_element,{x,1},1,{x,0}}.
    {put_tuple2,{x,0},{list,[{atom,data},{x,0}]}}.
    {deallocate,0}.
    return.
  {label,14}.
    {deallocate,0}.
    return.
  {label,15}.
    {move,{atom,unsupported},{x,0}}.
    return.


{function, ask, 2, 17}.
  {label,16}.
    {line,[{location,"artifacts/beam-local/part-2360/bounded_requests.erl",
                     31}]}.
    {func_info,{atom,bounded_requests},{atom,ask},2}.
  {label,17}.
    {'%',{var_info,{x,1},
                   [{type,{t_union,none,
                                   {t_cons,any,any},
                                   none,none,none,
                                   {t_bitstring,8,false}}}]}}.
    {select_val,{x,0},
                {f,22},
                {list,[{atom,a},
                       {f,21},
                       {atom,b},
                       {f,20},
                       {atom,c},
                       {f,19},
                       {atom,d},
                       {f,18}]}}.
  {label,18}.
    {move,{literal,{error,bad}},{x,0}}.
    return.
  {label,19}.
    {move,{literal,{ok,[]}},{x,0}}.
    return.
  {label,20}.
    {move,{literal,{ok,{1,y}}},{x,0}}.
    return.
  {label,21}.
    {move,{literal,{ok,{0,ts}}},{x,0}}.
    return.
  {label,22}.
    {move,{atom,miss},{x,0}}.
    return.


{function, module_info, 0, 24}.
  {label,23}.
    {line,[]}.
    {func_info,{atom,bounded_requests},{atom,module_info},0}.
  {label,24}.
    {move,{atom,bounded_requests},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 26}.
  {label,25}.
    {line,[]}.
    {func_info,{atom,bounded_requests},{atom,module_info},1}.
  {label,26}.
    {move,{x,0},{x,1}}.
    {move,{atom,bounded_requests},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
