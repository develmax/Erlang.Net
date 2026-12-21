namespace Erlang;

internal sealed record ErlDriverActorRequest(byte[] ActorIdentityEtf, byte[] Bytes);
