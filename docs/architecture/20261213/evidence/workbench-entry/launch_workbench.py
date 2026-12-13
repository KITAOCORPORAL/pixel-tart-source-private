"""Persistent isolated RC3 workbench entry; no sample project, service or memory guard."""
import hashlib
import json
import os
from pathlib import Path
import subprocess
import sys
import time


def sha(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def write(path, value):
    temporary = path.with_name(path.name + "." + str(os.getpid()) + ".tmp")
    temporary.write_text(json.dumps(value, indent=2) + "\n", encoding="utf-8")
    os.replace(temporary, path)


def main():
    entry = Path(__file__).resolve().parent
    profile = json.loads((entry / "profile.json").read_text(encoding="utf-8-sig"))
    product = Path(profile["productDirectory"]).resolve(strict=True)
    if not product.is_absolute() or Path(profile["experienceDirectory"]).resolve() != entry:
        raise ValueError("Entry/profile path mismatch")
    for name, expected in profile["sha256"].items():
        path = (product / name).resolve(strict=True)
        if path.parent != product or path.is_symlink() or sha(path) != expected:
            raise ValueError("Verified RC3 executable or assembly changed")
    runtime = entry / "runtime"
    for part in [runtime, entry / "local", entry / "temp"]:
        part.mkdir(exist_ok=True)
    env = {k: v for k, v in os.environ.items() if not k.upper().startswith(
        ("PIXELTART_", "PIXEL_TART_", "KITAO_", "SONY_", "ARCH_", "RETRY_", "DOTNET_", "COMPLUS_", "ASPNETCORE_", "KESTREL_"))}
    env.update(PIXEL_TART_ISOLATED_RUNTIME="1", PIXEL_TART_ISOLATED_RUNTIME_ROOT=str(runtime),
               LOCALAPPDATA=str(entry / "local"), TEMP=str(entry / "temp"), TMP=str(entry / "temp"))
    # Do not supply a workspace argument, service endpoint, native harness or startup hook.
    executable = product / "KitaoPhotoSelector.exe"
    started = time.time()
    app = subprocess.Popen([str(executable)], cwd=product, env=env)
    write(entry / "active.json", {"pid": app.pid, "launcherPid": os.getpid(), "startedAfterEpoch": started,
                                 "productVersion": profile["productVersion"], "memoryStopGuard": False,
                                 "servicesStarted": False, "startupHook": False})
    code = app.wait()
    write(entry / "last-exit.json", {"pid": app.pid, "exitCode": code, "memoryStopGuard": False,
                                    "forcedKill": False, "servicesStarted": False, "startupHook": False})
    # Preserve another click's active receipt instead of deleting its ownership marker.
    try:
        active = json.loads((entry / "active.json").read_text())
        if active.get("launcherPid") == os.getpid():
            (entry / "active.json").unlink()
    except FileNotFoundError:
        pass
    return code


if __name__ == "__main__":
    try:
        raise SystemExit(main())
    except Exception as error:
        # pythonw has no console. Report only exception type, never private paths or credentials.
        try:
            write(Path(__file__).resolve().with_name("launch-error.json"), {"errorType": type(error).__name__, "started": False})
        except OSError:
            pass
        raise SystemExit(1)
