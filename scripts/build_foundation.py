"""Build the foundation with the project-local SDK and package an explicit trusted catalog."""
from pathlib import Path
import hashlib,json,os,shutil,subprocess,sys

ROOT=Path(__file__).resolve().parents[1]
DOTNET=Path(os.environ.get('MEDIAHUB_DOTNET') or (str(ROOT/'dev-tools/dotnet/dotnet.exe') if (ROOT/'dev-tools/dotnet/dotnet.exe').exists() else shutil.which('dotnet') or 'dotnet'))
OUTPUT=ROOT/'src/MediaHub.Desktop/bin/Release/net10.0'
ENV=os.environ.copy()
ENV['DOTNET_ROOT']=str(DOTNET.parent)
ENV['NUGET_PACKAGES']=str(ROOT/'build-dotnet/packages')
ENV['DOTNET_CLI_HOME']=str(ROOT/'dev-tools/dotnet-home')

def run(args,log):
    with (ROOT/'validation'/log).open('w',encoding='utf-8') as out:
        result=subprocess.run([str(DOTNET),*args],cwd=ROOT,env=ENV,stdout=out,stderr=subprocess.STDOUT)
    if result.returncode:
        print((ROOT/'validation'/log).read_text(encoding='utf-8')[-12000:]);raise SystemExit(result.returncode)

def package():
    catalog=[]
    digest=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
    def copy_if_changed(source,dest):
        if not dest.exists() or digest(source)!=digest(dest):shutil.copy2(source,dest)
    for path in sorted((ROOT/'src/Extensions').glob('*/manifest.json')):
        manifest=json.loads(path.read_text(encoding='utf-8'))
        source=path.parent/'bin/Release/net10.0'
        dest=OUTPUT/'extensions'/manifest['id'];dest.mkdir(parents=True,exist_ok=True)
        copy_if_changed(path,dest/'manifest.json')
        for name in [manifest['assembly'],Path(manifest['assembly']).stem+'.deps.json']:
            copy_if_changed(source/name,dest/name)
        catalog.append({'directory':manifest['id'],'manifestSha256':digest(dest/'manifest.json'),'assemblySha256':digest(dest/manifest['assembly'])})
    # These five owned build packages were consolidated into media.video in alpha.10.
    # Never prune arbitrary installed packages or follow links outside this output.
    extension_root=(OUTPUT/'extensions').resolve()
    for extension_id in ['media.video.library','media.video.playback','media.video.organization','media.video.sites','media.video.downloads','media.documents.reader']:
        retired=extension_root/extension_id
        if retired.exists():
            if retired.is_symlink() or retired.resolve().parent!=extension_root:
                raise ValueError('Unsafe retired package path: '+str(retired))
            shutil.rmtree(retired)
    (OUTPUT/'extensions/catalog.json').write_text(json.dumps(catalog,indent=2)+'\n',encoding='utf-8')
    shutil.copy2(ROOT/'LICENSE',OUTPUT/'LICENSE')
    # Retire only the owned prototype poster files; never prune user assets.
    for source in (ROOT/'docs/design/direction-d/assets').glob('*.webp'):
        obsolete=OUTPUT/'assets'/source.name
        if obsolete.exists():
            assert obsolete.resolve().is_relative_to(OUTPUT.resolve()) and not obsolete.is_symlink()
            obsolete.unlink()
    for name in ['Avalonia.Controls.WebView.dll','WebView-LICENSE.txt']:
        obsolete=OUTPUT/name if name.endswith('.dll') else OUTPUT/'assets'/name
        if obsolete.exists():
            assert obsolete.resolve().is_relative_to(OUTPUT.resolve()) and not obsolete.is_symlink()
            obsolete.unlink()
    credits='<html lang="ru"><meta charset="utf-8"><title>Media Hub — лицензии</title><h1>Авторы и лицензии</h1><p>Media Hub: GPL-3.0-only.</p><p>Golos Text и Literata: SIL OFL1.1.</p><p><a href="Literata-OFL.txt">Literata license</a></p><p>Tabler Icons3.54.0: MIT.</p><p>MonoTorrent3.0.2, Mono.Nat3.0.0, ReusableTasks4.0.0: MIT. Полные тексты: <a href="MonoTorrent-LICENSE.txt">MonoTorrent</a>, <a href="Mono.Nat-LICENSE.txt">Mono.Nat</a>, <a href="ReusableTasks-LICENSE.txt">ReusableTasks</a>.</p><p>LibVLCSharp3.10.2 and VideoLAN.LibVLC.Windows3.0.24: LGPL-2.1-or-later. <a href="LibVLC-LGPL-2.1.txt">License</a>; <a href="LibVLC-SOURCES.txt">source/rebuild information</a>.</p><p><a href="Tabler-LICENSE.txt">Tabler license</a></p></html>'
    (OUTPUT/'assets/CREDITS.html').write_text(credits,encoding='utf-8')
    return catalog

if __name__=='__main__':
    run(['restore','MediaHub.slnx','--locked-mode','--configfile','NuGet.Config','-p:NuGetAudit=false'],'foundation-restore.log')
    run(['build','MediaHub.slnx','-c','Release','--no-restore','--disable-build-servers'],'foundation-build.log')
    catalog=package()
    print(json.dumps({'built':True,'modules':len(catalog),'output':str(OUTPUT),'catalog':catalog},ensure_ascii=False,indent=2))
