"""Self-contained alpha package. Never includes profiles, tests or local SDK."""
from pathlib import Path
import hashlib,json,os,shutil,subprocess,tempfile,xml.etree.ElementTree as ET,zipfile
from build_foundation import ROOT,OUTPUT,ENV,run

def publish():
    version=ET.parse(ROOT/'src/Directory.Build.props').findtext('.//Version')
    artifacts=ROOT/'artifacts';artifacts.mkdir(exist_ok=True)
    target=Path(tempfile.mkdtemp(prefix='MediaHub-'+version+'-win-x64-',dir=artifacts)).resolve()
    assert target.parent==artifacts.resolve()
    run(['publish','src/MediaHub.Desktop/MediaHub.Desktop.csproj','-c','Release','-r','win-x64','--self-contained','true','--no-restore','--disable-build-servers','-p:PublishSingleFile=false','-p:PublishTrimmed=false','-o',str(target)],'stage3-publish.log')
    shutil.copytree(OUTPUT/'extensions',target/'extensions')
    shutil.copy2(ROOT/'LICENSE',target/'LICENSE')
    shutil.copy2(OUTPUT/'assets/CREDITS.html',target/'assets/CREDITS.html')
    (target/'START.txt').write_text('Media Hub alpha '+version+'\nRun MediaHub.Desktop.exe. .NET is included.\nProfile: %LOCALAPPDATA%/MediaHub; override: --profile <directory>. Schema3 upgrades back up the old database before migration.\nThe close button asks whether to hide or exit; remember the choice or change it in Settings. Tray / Exit completely always exits.\nSaved sites open in the system browser. HTTP/torrent/magnet downloads and durable queue are connected. No embedded browser or WebView2 dependency. Physical media folders and video listing are available in Media next to the executable; this is also the default download destination. Copy-only local video import with preview, SHA-256 verification and conflict handling is available. Persistent catalog, filename metadata, local PNG/JPEG covers, manual editing, missing/duplicate handling and previewed recoverable file organization are available. Local video playback with pause/seek/volume and saved position is available from video details. Audio/subtitle selection, external subtitles, speed/delays, watched marks, next episode, fullscreen and keyboard controls are available. An optional per-user setup executable is built separately. Fully exit Media Hub before updating; setup preserves Media and the separate profile. Uninstall also preserves user media/profile. This alpha is unsigned. Document reader and peers remain unavailable.\nGPL-3.0-only. Third-party notices: assets/CREDITS.html and license files.\nBefore replacing or removing this package directory, preserve its Media directory and all other download destinations. Preserve the separate profile and its covers. Organization keeps recovery backups beside original files until explicitly restored or managed.\n',encoding='utf-8')
    assert (target/'libvlc/win-x64/libvlc.dll').is_file() and (target/'libvlc/win-x64/plugins').is_dir()
    assert (target/'coreclr.dll').is_file() and (target/'e_sqlite3.dll').is_file()
    assert not (target/'Avalonia.Headless.dll').exists() and not (target/'profile').exists()
    digest=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
    manifest={'version':version,'rid':'win-x64','selfContained':True,'runtime':'10.0.12','root':str(target.relative_to(ROOT)),'files':{p.relative_to(target).as_posix():digest(p) for p in sorted(target.rglob('*')) if p.is_file()}}
    (target/'publish-manifest.json').write_text(json.dumps(manifest,indent=2)+'\n',encoding='utf-8')
    reportdir=ROOT/'validation/stage3/published';reportdir.mkdir(parents=True,exist_ok=True)
    profile=Path(tempfile.mkdtemp(prefix='mediahub-publish-profile-')).resolve()
    try:
        environment=ENV.copy();environment['DOTNET_ROOT']=str(profile/'no-dotnet');environment['DOTNET_MULTILEVEL_LOOKUP']='0'
        for index in [1,2]:
            report=reportdir/('startup-'+str(index)+'.json')
            result=subprocess.run([str(target/'MediaHub.Desktop.exe'),'--smoke-profile','--profile',str(profile),'--report',str(report)],env=environment,cwd=target,capture_output=True,timeout=30)
            if result.returncode:raise RuntimeError('Published startup failed: '+str(result.returncode))
            data=json.loads(report.read_text(encoding='utf-8'));assert data['passed'] and len(data['packages'])==3 and not data['recoveredUnclean']
            assert Path(data['runtimeDirectory']).resolve()==target
    finally:
        assert profile.parent==Path(tempfile.gettempdir()).resolve() and profile.name.startswith('mediahub-publish-profile-')
        shutil.rmtree(profile)
    archive=artifacts/('MediaHub-'+version+'-win-x64.zip')
    with zipfile.ZipFile(archive,'w',zipfile.ZIP_DEFLATED) as zipped:
        for path in sorted(target.rglob('*')):
            if path.is_file():zipped.write(path,path.relative_to(target))
    report={'passed':True,'version':version,'directory':str(target.relative_to(ROOT)),'archive':str(archive.relative_to(ROOT)),'sha256':digest(archive),'hostSha256':digest(target/'MediaHub.Desktop.dll'),'manifestSha256':digest(target/'publish-manifest.json'),'scope':'Self-contained package and two fresh/reopened profile CLI smokes on this host. Not clean Windows VM evidence.'}
    (ROOT/'validation/stage3-publish.json').write_text(json.dumps(report,indent=2)+'\n',encoding='utf-8');return report

if __name__=='__main__':print(json.dumps(publish(),indent=2))
