"""Create a self-contained MiniPaint desktop package on its target operating system."""
from pathlib import Path
import argparse
import plistlib
import platform
import shutil
import subprocess
import tarfile
import tempfile
import zipfile

ROOT = Path(__file__).resolve().parents[1]
ASSETS = ROOT / "Assets"


def run(*args):
    subprocess.run(list(map(str, args)), cwd=ROOT, check=True)


def archive_zip(folder, output):
    with zipfile.ZipFile(output, "w", zipfile.ZIP_DEFLATED, compresslevel=6) as archive:
        for path in sorted(folder.rglob("*")):
            if path.is_file():
                archive.write(path, path.relative_to(folder.parent))


def package_windows(published, output, name):
    target = published.parent / "MiniPaint"
    published.rename(target)
    archive_zip(target, output / f"{name}.zip")


def package_mac(published, output, name, version):
    app = published.parent / "MiniPaint.app"
    contents = app / "Contents"
    resources = contents / "Resources"
    resources.mkdir(parents=True)
    published.rename(contents / "MacOS")
    shutil.copy2(ASSETS / "Paint.icns", resources / "Paint.icns")
    info = {
        "CFBundleName": "MiniPaint", "CFBundleDisplayName": "小畫家",
        "CFBundleIdentifier": "io.github.goldshoot0720.minipaint",
        "CFBundlePackageType": "APPL", "CFBundleExecutable": "MiniPaint",
        "CFBundleIconFile": "Paint.icns", "CFBundleVersion": version,
        "CFBundleShortVersionString": version, "NSHighResolutionCapable": True,
    }
    with (contents / "Info.plist").open("wb") as stream:
        plistlib.dump(info, stream)
    run("codesign", "--force", "--deep", "--sign", "-", "--timestamp=none", app)
    run("codesign", "--verify", "--deep", "--strict", app)
    run("ditto", "-c", "-k", "--keepParent", app, output / f"{name}.zip")


def package_linux(published, output, name, version):
    with tarfile.open(output / f"{name}.tar.gz", "w:gz", compresslevel=6) as archive:
        archive.add(published, arcname="MiniPaint")
        archive.add(ASSETS / "Paint.png", arcname="MiniPaint/Paint.png")
    root = published.parent / "deb"
    target = root / "opt/minipaint"
    target.parent.mkdir(parents=True)
    published.rename(target)
    for source, destination in (
        (ASSETS / "Paint.png", "usr/share/icons/hicolor/512x512/apps/minipaint.png"),
        (ROOT / "packaging/minipaint.desktop", "usr/share/applications/minipaint.desktop"),
    ):
        dest = root / destination
        dest.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(source, dest)
    control = root / "DEBIAN/control"
    control.parent.mkdir()
    control.write_text(
        f"Package: minipaint\nVersion: {version}\nArchitecture: amd64\n"
        "Maintainer: WinPaintMacPaint project <191666350+goldshoot0720@users.noreply.github.com>\n"
        "Section: graphics\nPriority: optional\n"
        "Depends: libc6, libgcc-s1, libstdc++6, libfontconfig1, libx11-6, libxext6, libxrender1, libice6, libsm6\n"
        "Recommends: fonts-noto-cjk\n"
        "Description: Traditional Chinese desktop painting application with editable layers\n",
        encoding="utf-8",
    )
    run("dpkg-deb", "--root-owner-group", "-Zxz", "-z3", "--build", root, output / f"{name}.deb")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("rid", choices=["win-x64", "linux-x64", "osx-arm64", "osx-x64"])
    parser.add_argument("version")
    args = parser.parse_args()
    if not all(x.isdigit() for x in args.version.split(".")) or len(args.version.split(".")) != 3:
        parser.error("version must be a numeric major.minor.patch")
    system = {"Windows": "win", "Linux": "linux", "Darwin": "osx"}[platform.system()]
    if args.rid.split("-")[0] != system:
        parser.error("run on the target operating system")
    output = ROOT / "out/packages"
    output.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory() as tmp:
        published = Path(tmp) / "publish"
        mac_options = ["-p:PublishSingleFile=true", "-p:IncludeNativeLibrariesForSelfExtract=true",
                       "-p:EnableCompressionInSingleFile=true"] if system == "osx" else []
        run("dotnet", "publish", "MiniPaint.csproj", "-c", "Release", "-r", args.rid,
            "--self-contained", "true", "-p:DebugType=None", "-p:DebugSymbols=false",
            *mac_options, f"-p:Version={args.version}", "-o", published)
        name = f"MiniPaint-{args.version}-{args.rid}"
        if system == "win":
            package_windows(published, output, name)
        elif system == "osx":
            package_mac(published, output, name, args.version)
        else:
            package_linux(published, output, name, args.version)


if __name__ == "__main__":
    main()
