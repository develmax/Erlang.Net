from pathlib import Path
import os, secrets, socket, subprocess, time
from contextlib import contextmanager

@contextmanager
def service(args, env):
    proc = subprocess.Popen(args, env=env, stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL)
    try:
        yield proc
    finally:
        if proc.poll() is None:
            proc.terminate()
        proc.wait(timeout=5)

def remote(escript):
    binary = Path(escript).resolve().parent
    epmd = binary.parent / "erts-17.1.4/bin/epmd.exe"
    with socket.socket() as sock:
        sock.bind(("127.0.0.1", 0))
        port = str(sock.getsockname()[1])
    env = dict(os.environ, ERL_EPMD_PORT=port, ERL_INETRC=str(Path(__file__).with_name("inetrc").resolve()), ERL_CRASH_DUMP="NUL")
    common = ["+S", "2:2", "-start_epmd", "false", "-setcookie", secrets.token_hex(24),
              "-kernel", "inet_gethost_native", "true", "inet_dist_use_interface", "{127,0,0,1}"]
    result = []
    with service([epmd, "-address", "127.0.0.1", "-port", port], env) as server:
        time.sleep(0.3)
        if server.poll() is not None:
            raise RuntimeError("Private epmd unavailable")
        for visible in ["false", "true"]:
            node = "worker" + visible + "@127.0.0.1"
            args = [binary / "erl.exe", *common, "-name", node, "-noshell"]
            if visible == "false":
                args.append("-hidden")
            args.extend(["-eval", "receive after 30000 -> halt() end."])
            with service(args, env) as worker:
                for _ in range(60):
                    if worker.poll() is not None:
                        raise RuntimeError("OTP worker stopped")
                    names = subprocess.check_output([epmd, "-port", port, "-names"],env=env,text=True)
                    if node.split("@")[0] in names:
                        break
                    time.sleep(0.1)
                else:
                    raise TimeoutError("OTP worker did not register")
                master = dict(env, ERL_FLAGS=" ".join([*common,"-name","observer"+visible+"@127.0.0.1"]))
                output = subprocess.check_output([escript, Path(__file__).with_name("remote.escript"),node,visible],
                                                 env=master,text=True,timeout=18)
                result.extend(line for line in output.splitlines() if line.startswith("remote "))
    return result

if __name__ == "__main__":
    import sys
    print(remote(sys.argv[1]))
