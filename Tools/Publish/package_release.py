"""
Empaqueta las builds para una GitHub Release.

    python Tools/Publish/package_release.py 0.1.1 [--check TEXTO ...]

Lee Builds/Windows/SC Telemetry X.Y.Z, Builds/Android/SC Telemetry X.Y.Z/SC Telemetry.apk y Builds/Linux, y deja en
Builds/Release: SCTelemetry-Windows.zip, SCTelemetry.apk y SCTelemetry-Linux.tar.gz (los nombres que enlaza el README).
Excluye las carpetas *_DoNotShip, pone permisos de ejecución en Linux y busca datos personales dentro: la carpeta de tu
usuario, los emails del historial de git que no sean el anónimo de GitHub y los textos que pases con --check
(tu nick, tu id de jugador...). No guarda ningún dato personal en este fichero.
"""
import argparse, glob, os, shutil, subprocess, sys, tarfile, zipfile

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
BUILDS = os.path.join(ROOT, "Builds")


def personal_patterns(extra):
    pats = set(x for x in extra if x)
    home = os.environ.get("USERPROFILE") or os.environ.get("HOME")
    if home:
        pats.add(home)
        pats.add(home.replace("\\", "/"))
    try:
        emails = subprocess.run(["git", "-C", ROOT, "log", "--all", "--format=%ae%n%ce"], capture_output=True, text=True).stdout.split()
        pats.update(e for e in emails if "noreply" not in e)
    except OSError:
        pass
    return sorted(pats)


def scan(name, data, pats):
    hits = [p for p in pats if p.encode("utf-8") in data or p.encode("utf-16-le") in data]
    if hits:
        print(f"  !! {name}: {len(hits)} dato(s) personal(es)")
    return bool(hits)


def files(root):
    for p in sorted(glob.glob(os.path.join(root, "**", "*"), recursive=True)):
        # El marcador NO_PUBLICAR solo avisa al empaquetador: no debe viajar dentro del zip
        if os.path.isfile(p) and "DoNotShip" not in p and os.path.basename(p) != "NO_PUBLICAR_lleva_naves.txt":
            yield p, os.path.relpath(p, root).replace("\\", "/")


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("version")
    ap.add_argument("--check", nargs="*", default=[], help="textos que no deben aparecer (nick, id...)")
    ap.add_argument("--con-naves", action="store_true", help="empaqueta aunque la build lleve naves (con permiso)")
    a = ap.parse_args()
    pats = personal_patterns(a.check)

    win = os.path.join(BUILDS, "Windows", f"SC Telemetry {a.version}")
    apk = os.path.join(BUILDS, "Android", f"SC Telemetry {a.version}", "SC Telemetry.apk")
    lin = os.path.join(BUILDS, "Linux")
    out = os.path.join(BUILDS, "Release")
    local = [d for d in (win, os.path.dirname(apk), lin) if os.path.exists(os.path.join(d, "NO_PUBLICAR_lleva_naves.txt"))]
    if local and not a.con_naves:
        sys.exit("Estas builds llevan naves de uso personal. Para empaquetarlas igualmente, añade --con-naves: "
                 + ", ".join(local))
    if local:
        print("AVISO: empaquetando builds con naves (--con-naves). Los ficheros salen con la release:", ", ".join(local))
    shutil.rmtree(out, ignore_errors=True)
    os.makedirs(out)
    found = False

    if os.path.isdir(win):
        with zipfile.ZipFile(os.path.join(out, "SCTelemetry-Windows.zip"), "w", zipfile.ZIP_DEFLATED, compresslevel=9) as z:
            for p, rel in files(win):
                found |= scan(rel, open(p, "rb").read(), pats)
                z.write(p, "SC Telemetry/" + rel)
    else:
        print("Sin build de Windows:", win)

    if os.path.isdir(lin) and glob.glob(os.path.join(lin, "*.x86_64")):
        with tarfile.open(os.path.join(out, "SCTelemetry-Linux.tar.gz"), "w:gz", compresslevel=9) as t:
            for p, rel in files(lin):
                found |= scan(rel, open(p, "rb").read(), pats)
                info = t.gettarinfo(p, "SC Telemetry/" + rel)
                info.mode = 0o755 if rel.endswith((".x86_64", ".so")) or ".so." in rel else 0o644
                info.uid = info.gid = 0
                info.uname = info.gname = ""
                with open(p, "rb") as f:
                    t.addfile(info, f)
    else:
        print("Sin build de Linux:", lin)

    if os.path.isfile(apk):
        with zipfile.ZipFile(apk) as z:
            for n in z.namelist():
                found |= scan(n, z.read(n), pats)
        shutil.copy2(apk, os.path.join(out, "SCTelemetry.apk"))
    else:
        print("Sin build de Android:", apk)

    for f in sorted(os.listdir(out)):
        print(f"{f}: {os.path.getsize(os.path.join(out, f)) / 1048576:.1f} MB")
    if found:
        print("ATENCIÓN: hay datos personales en las builds. Revisa antes de publicar.")
        sys.exit(1)
    print("Sin datos personales.")


if __name__ == "__main__":
    main()
