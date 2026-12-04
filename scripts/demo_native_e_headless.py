"""Render and exercise the real native E UI in memory, without Windows input."""
from pathlib import Path
import os, subprocess, json, hashlib

ROOT=Path(__file__).resolve().parents[1]
OUT=ROOT/'artifacts/Headless-E-Demo'
PROJECT=ROOT/'tests/MediaHub.NativeE.Headless/MediaHub.NativeE.Headless.csproj'
ENV=os.environ.copy()
SDK=ROOT/'dev-tools/dotnet/dotnet.exe'
ENV.update(DOTNET_ROOT=str(SDK.parent),NUGET_PACKAGES=str(ROOT/'build-dotnet/packages'),DOTNET_CLI_HOME=str(ROOT/'dev-tools/dotnet-home'))
OUT.mkdir(parents=True,exist_ok=True)
for name,args in [
    ('restore',['restore',str(PROJECT),'--configfile',str(ROOT/'NuGet.Config'),'-p:NuGetAudit=false']),
    ('build',['build',str(PROJECT),'-c','Release','--no-restore','--disable-build-servers']),
    ('demo',['run','--project',str(PROJECT),'-c','Release','--no-build','--',str(OUT)])]:
    result=subprocess.run([str(SDK),*args],cwd=ROOT,env=ENV,capture_output=True,text=True,encoding='utf-8',errors='replace')
    (OUT/(name+'.log')).write_text(result.stdout+result.stderr,encoding='utf-8')
    if name=='demo' or result.returncode:print(result.stdout+result.stderr)
    if result.returncode:raise SystemExit(result.returncode)
report=json.loads((OUT/'report.json').read_text(encoding='utf-8'))
report['sourceSha256']={str(p.relative_to(ROOT)).replace('\\','/'):hashlib.sha256(p.read_bytes()).hexdigest()
    for folder in [ROOT/'docs/design/native-e',PROJECT.parent] for p in sorted(folder.glob('*')) if p.suffix in {'.cs','.csproj','.json'} and p.name!='REVIEW.json'}
(OUT/'report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2),encoding='utf-8')
from PIL import Image
names=['light-1360-library','light-1360-collapsed','light-1360-dialog','dark-1360-library','dark-1360-player','dark-1360-menu']
images=[Image.open(OUT/(name+'.png')).convert('RGB') for name in names]
images[0].save(OUT/'headless-demo.gif',save_all=True,append_images=images[1:],duration=[1600,1400,1800,1600,1800,1800],loop=0,disposal=2)
for im in images:im.close()
summary={k:report[k] for k in ['passed','backend','renderer','osInputUsed','nativeDesktopWindowCreated','elapsedMs','layouts','checks']}
summary.update(report='artifacts/Headless-E-Demo/report.json',animation='artifacts/Headless-E-Demo/headless-demo.gif',
    animationSha256=hashlib.sha256((OUT/'headless-demo.gif').read_bytes()).hexdigest())
(ROOT/'validation/native-e-headless.json').write_text(json.dumps(summary,ensure_ascii=False,indent=2),encoding='utf-8')
print(json.dumps({k:report[k] for k in ['passed','backend','renderer','osInputUsed','nativeDesktopWindowCreated','elapsedMs','layouts','checks']},indent=2))
