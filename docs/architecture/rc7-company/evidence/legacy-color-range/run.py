"""Bind the legacy HSL probe to a packaged build and run it on a non-input desktop."""
import hashlib
import json
import os
from pathlib import Path
import subprocess
import sys
import time

LIMIT = 2 * 1024**3
HERE = Path(__file__).resolve().parent
REPO = HERE.parents[4]
DLLS = {"main": "KitaoPhotoSelector.dll", "core": "RAWSelectionAssistant.Core.dll"}


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def write(path, value):
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


def sha(path):
    return hashlib.file_digest(path.open("rb"), "sha256").hexdigest()


def worker(root, product):
    import psutil

    for phase in ("edit", "reopen"):
        args = [root / "bin/RangeProbe.exe", root, REPO / "src/RAWSelectionAssistant/App.xaml", phase, product]
        peaks = dict(privateBytes=0, workingSetBytes=0)
        stopped = False
        with (root / f"{phase}-process.log").open("wb") as log:
            proc = subprocess.Popen(args, cwd=root, stdout=log, stderr=subprocess.STDOUT,
                                    creationflags=subprocess.CREATE_NO_WINDOW)
            owned = psutil.Process(proc.pid)
            while proc.poll() is None:
                try:
                    sample = owned.memory_info()
                except psutil.NoSuchProcess:
                    break
                peaks["privateBytes"] = max(peaks["privateBytes"], sample.private)
                peaks["workingSetBytes"] = max(peaks["workingSetBytes"], sample.peak_wset)
                if max(peaks.values()) >= LIMIT:
                    proc.kill()
                    stopped = True
                    break
                time.sleep(.02)
            code = proc.wait()
        write(root / f"{phase}-guard.json", dict(exitCode=code, stopped=stopped, limitBytes=LIMIT, **peaks))
        if code or stopped:
            return 1
    return 0


def main(release, dotnet, root):
    product = release / "unpacked/GuangJing-x64"
    manifest = read(release / "package.json")
    root.mkdir(parents=True)
    env = dict(os.environ, DOTNET_ROOT=str(dotnet.parent), PIXEL_TART_ISOLATED_RUNTIME="1",
               PIXEL_TART_ISOLATED_RUNTIME_ROOT=str(root / "runtime"), KITAO_PRIVATE_HOST_TIMEOUT_SECONDS="100")
    for key in ("PIXEL_TART_HUMAN_ACCEPTANCE", "PIXEL_TART_ACCEPTANCE_ROOT"):
        env.pop(key, None)

    def build(project, name, *options):
        with (root / f"{name}-build.log").open("wb") as log:
            subprocess.run([dotnet, "build", project, "-c", "Release", "--artifacts-path", root / f"build-{name}",
                            "-o", root / name, "-p:NuGetAudit=false", "--nologo", *options],
                           check=True, stdout=log, stderr=subprocess.STDOUT, env=env)

    build(HERE / "RangeProbe.csproj", "bin", f"-p:ProductDir={product}")
    build(REPO / "tools/PrivateWpfHost/PrivateWpfHost.csproj", "host")
    for dll in DLLS.values():
        expected = manifest["files"]["GuangJing-x64/" + dll]["sha256"]
        if sha(product / dll) != expected or sha(root / "bin" / dll) != expected:
            raise ValueError("Published DLL differs: " + dll)
    run = subprocess.run([root / "host/PrivateWpfHost.exe", sys.executable, __file__, root / "host.json",
                          "--worker", root, product], env=env)
    host = read(root / "host.json")
    if run.returncode or host["exitCode"] or host["interactiveStation"] or host["switchedInputDesktop"] or host["inputInjected"]:
        raise RuntimeError("Isolated WPF run failed. See host and phase logs in the run directory.")
    edit, reopen = (read(root / f"{phase}.json") for phase in ("edit", "reopen"))
    for key, dll in DLLS.items():
        if edit["fingerprint"][key] != sha(product / dll) or reopen["fingerprint"][key] != sha(product / dll):
            raise ValueError("Loaded DLL differs: " + dll)
    if edit["fingerprint"] != reopen["fingerprint"] or edit["pid"] == reopen["pid"]:
        raise ValueError("Reopen must use the same input and binaries in a new process.")
    recipe = json.loads(edit.pop("range"))
    evidence = dict(sourceCommit=manifest["sourceCommit"],
                    isolation={key: host[key] for key in ("interactiveStation", "inputInjected", "switchedInputDesktop")},
                    edit=edit, reopen=reopen,
                    guards={phase: read(root / f"{phase}-guard.json") for phase in ("edit", "reopen")})
    evidence["edit"].pop("variant")
    evidence["edit"]["parameters"] = recipe["NumericParameters"]
    write(root / "results.json", evidence)


if __name__ == "__main__":
    if sys.argv[1] == "--worker":
        sys.exit(worker(*map(Path, sys.argv[2:])))
    if len(sys.argv) != 4:
        sys.exit("run.py RELEASE_ROOT DOTNET_EXE NEW_RUN_DIRECTORY")
    main(*(Path(arg).resolve() for arg in sys.argv[1:]))
