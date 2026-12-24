#include <erl_nif.h>
#include <string.h>
static ErlNifResourceType *type;
static int load(ErlNifEnv *env, void **priv, ERL_NIF_TERM info) {
    type = enif_open_resource_type(env, NULL, "heap_resource", NULL, ERL_NIF_RT_CREATE, NULL);
    return type == NULL;
}
static ERL_NIF_TERM make(ErlNifEnv *env, int argc, const ERL_NIF_TERM argv[]) {
    unsigned bytes;
    int use_binary;
    if (!enif_get_uint(env, argv[0], &bytes) || bytes < 100 || bytes > 1048576 ||
        !enif_get_int(env, argv[1], &use_binary)) return enif_make_badarg(env);
    void *data = enif_alloc_resource(type, bytes);
    if (!data) return enif_make_badarg(env);
    memset(data, 0, bytes);
    ERL_NIF_TERM term = use_binary ? enif_make_resource_binary(env, data, data, 100)
                                 : enif_make_resource(env, data);
    enif_release_resource(data);
    return term;
}
static ErlNifFunc funcs[] = {{"make", 2, make, 0}};
ERL_NIF_INIT(heap_resource, funcs, load, NULL, NULL, NULL)
