"""Build a self-contained Branch.app without relying on the host filesystem's executable bits."""
from pathlib import Path
import argparse, hashlib, json, os, platform, plistlib, shutil, struct, subprocess, tempfile, zipfile
import xml.etree.ElementTree as ET

root = Path(__file__).resolve().parents[1]
project = root / "mac" / "Branch.Mac.csproj"
version = ET.parse(project).findtext("./PropertyGroup/Version")
out = root / "dist"
out.mkdir(exist_ok=True)

def run(*cmd):
    subprocess.run(list(map(str,cmd)), cwd=root, check=True)

def package(cpu, signer):
    name = "Apple-Silicon" if cpu == "arm64" else "Intel"
    target = out / ("Branch-macOS-" + name + ".zip")
    with tempfile.TemporaryDirectory(dir=out) as tmp:
        bundle = Path(tmp) / "Branch.app"
        contents = bundle / "Contents"
        binaries = contents / "MacOS"
        resources = contents / "Resources"
        resources.mkdir(parents=True)
        run("dotnet", "publish", project,"-c","Release","-r","osx-"+cpu,"--self-contained","true",
            "-p:UseAppHost=true","-p:PublishSingleFile=true","-p:IncludeNativeLibrariesForSelfExtract=false","-o",binaries)
        for item in ("Branch","libAvaloniaNative.dylib","libHarfBuzzSharp.dylib","libSkiaSharp.dylib"):
            if not (binaries / item).is_file(): raise ValueError("Missing " + item)
        with (binaries / "Branch").open("rb") as stream:
            magic,arch=struct.unpack("<II",stream.read(8))
            assert magic == 0xfeedfacf and arch == {"arm64":0x0100000c,"x64":0x01000007}[cpu]
        info = dict(CFBundleName="Branch",CFBundleDisplayName="Branch",CFBundleExecutable="Branch",
            CFBundleIdentifier="com.github.kim-gihyun.branch",CFBundleIconFile="Branch.icns",
            CFBundleInfoDictionaryVersion="6.0",CFBundlePackageType="APPL",CFBundleVersion=version,
            CFBundleShortVersionString=version,NSHighResolutionCapable=True,LSMinimumSystemVersion="14.0",
            NSDocumentsFolderUsageDescription="Show document sizes and review duplicate files.",
            NSDownloadsFolderUsageDescription="Show downloads and review duplicate files.",
            NSDesktopFolderUsageDescription="Show desktop folders and review duplicate files.",
            NSRemovableVolumesUsageDescription="Show the sizes of folders on a selected volume.",
            NSNetworkVolumesUsageDescription="Show the sizes of folders on a selected volume.")
        (contents / "Info.plist").write_bytes(plistlib.dumps(info))
        ico=(root/"src/Branch.ico").read_bytes()
        size,offset=struct.unpack_from("<II",ico,14)
        png=ico[offset:offset+size]
        assert png[:4] == b"\x89PNG" and ico[6:8]==b"\x80\x80"
        (resources/"Branch.icns").write_bytes(struct.pack(">4sI4sI",b"icns",size+16,b"ic07",size+8)+png)
        for file in ["LICENSE","src/Inter-OFL.txt","mac/README.md"]:
            shutil.copyfile(root/file,resources/Path(file).name)
        packs=Path.home()/".nuget"/"packages"
        if os.getenv("NUGET_PACKAGES"): packs=Path(os.environ["NUGET_PACKAGES"])
        depsfile=root/"mac/obj/Release/net10.0"/("osx-"+cpu)/"Branch.deps.json"
        deps=json.loads(depsfile.read_text(encoding="utf-8-sig"))
        notices=["MIT License", ""]
        original_size=(binaries/"Branch").stat().st_size
        for key,dep in deps["libraries"].items():
            if dep.get("type") not in ("package","runtimepack"): continue
            directory=packs/dep.get("path",key.removeprefix("runtimepack.").lower())
            if not directory.exists():raise ValueError("Package folder missing: "+str(directory))
            for spec in directory.glob("*.nuspec"):
                metadata=ET.parse(spec)
                if metadata.findtext(".//{*}license")=="MIT":
                    notice=metadata.findtext(".//{*}copyright") or metadata.findtext(".//{*}authors")
                    notices.append(key+" - "+notice)
            for f in directory.iterdir():
                if f.is_file() and f.name.lower().startswith(("license","third-party-notices","thirdpartynotices","notice.")):
                    shutil.copyfile(f,resources/(key.split("/")[0]+"-"+f.name))
        notices.extend(["", (root/"LICENSE").read_text(encoding="utf-8").split("\n\n",2)[2]])
        (resources/"MIT-NOTICES.txt").write_text("\n".join(notices),encoding="utf-8")
        (binaries/"Branch").chmod(0o755)
        if platform.system()=="Darwin" and not signer:
            for lib in binaries.glob("*.dylib"):
                run("codesign","--force","--sign","-","--timestamp=none",lib)
            run("codesign","--force","--sign","-","--timestamp=none",bundle)
            run("codesign","--verify","--deep","--strict",bundle)
        else:
            run(signer or "rcodesign","sign","--timestamp-url","none",bundle)
        if (binaries/"Branch").stat().st_size < original_size - 2_000_000:
            raise ValueError("Signing truncated the executable")
        manifest=plistlib.loads((contents/"_CodeSignature"/"CodeResources").read_bytes())["files2"]
        for item in contents.rglob("*"):
            if not item.is_file() or item.name in ("Info.plist","Branch","CodeResources"):continue
            if item.relative_to(contents).as_posix() not in manifest: raise ValueError("Unsealed file: "+item.name)
        with zipfile.ZipFile(target,"w",compression=zipfile.ZIP_DEFLATED,compresslevel=6) as z:
            for f in sorted(bundle.rglob("*")):
                if not f.is_file(): continue
                arc=f.relative_to(bundle.parent).as_posix()
                entry=zipfile.ZipInfo(arc,(2026,1,1,0,0,0))
                entry.create_system=3
                entry.external_attr=(0o100755 if f.name=="Branch" or f.suffix==".dylib" else 0o100644)<<16
                z.writestr(entry, f.read_bytes(),compress_type=zipfile.ZIP_DEFLATED)
        with zipfile.ZipFile(target) as z:
            assert z.testzip() is None
            assert z.getinfo("Branch.app/Contents/MacOS/Branch").external_attr>>16 == 0o100755
            assert "Branch.app/Contents/_CodeSignature/CodeResources" in z.namelist()
        print(hashlib.sha256(target.read_bytes()).hexdigest(),target.name)

if __name__=="__main__":
    parser=argparse.ArgumentParser()
    parser.add_argument("--rcodesign",help="Path to the rcodesign executable on non-Mac hosts")
    parser.add_argument("--cpu",choices=["arm64","x64"])
    args=parser.parse_args()
    for cpu in ([args.cpu] if args.cpu else ["arm64","x64"]): package(cpu,args.rcodesign)
