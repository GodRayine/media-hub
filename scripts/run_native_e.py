"""Build/launch isolated native E proposal; never load the application's profile."""
from pathlib import Path
import argparse, os, subprocess, json, hashlib, zipfile

ROOT=Path(__file__).resolve().parents[1]
PROJECT=ROOT/'docs/design/native-e/NativeE.csproj'
OUT=ROOT/'artifacts/MediaHub-Native-E'

def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--build-only',action='store_true')
    args=parser.parse_args()
    env=os.environ.copy()
    sdk=ROOT/'dev-tools/dotnet/dotnet.exe'
    env.update(DOTNET_ROOT=str(sdk.parent),NUGET_PACKAGES=str(ROOT/'build-dotnet/packages'),DOTNET_CLI_HOME=str(ROOT/'dev-tools/dotnet-home'))
    out=ROOT/'validation/native-e';out.mkdir(parents=True,exist_ok=True)
    for label,cmd in [
        ('restore',['restore',str(PROJECT),'--configfile',str(ROOT/'NuGet.Config'),'-r','win-x64','-p:NuGetAudit=false']),
        ('publish',['publish',str(PROJECT),'-c','Release','-r','win-x64','--self-contained','true','--no-restore','--disable-build-servers','-o',str(OUT)])]:
        with (out/(label+'.log')).open('w',encoding='utf-8') as log:
            result=subprocess.run([str(sdk),*cmd],cwd=ROOT,env=env,stdout=log,stderr=subprocess.STDOUT)
        if result.returncode:
            print((out/(label+'.log')).read_text(encoding='utf-8')[-14000:]);raise SystemExit(result.returncode)
    archive=ROOT/'artifacts/MediaHub-Native-E.zip'
    with zipfile.ZipFile(archive,'w',zipfile.ZIP_DEFLATED) as z:
        for path in sorted(OUT.rglob('*')):
            if path.is_file():z.write(path,Path(OUT.name)/path.relative_to(OUT))
    report={'built':True,'proposal':'E','runtime':'Avalonia12.1.6/.NET10/win-x64/self-contained','exe':str(OUT/'MediaHub.NativeE.exe'),
        'zip':str(archive),'zipSha256':hashlib.sha256(archive.read_bytes()).hexdigest(),'productionProfileAccess':False}
    if not args.build_only:
        proc=subprocess.Popen([str(OUT/'MediaHub.NativeE.exe')],cwd=OUT,creationflags=subprocess.CREATE_NO_WINDOW)
        report['pid']=proc.pid
    (out/'build.json').write_text(json.dumps(report,indent=2),encoding='utf-8')
    print(json.dumps(report,indent=2))

if __name__=='__main__':main()
