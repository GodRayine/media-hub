"""Build self-contained desktop artifacts; never invoke hidden functional tests."""
from pathlib import Path
import hashlib,json,os,shutil,tarfile,tempfile,xml.etree.ElementTree as ET,zipfile
from build_foundation import ROOT,OUTPUT,ENV,run,package
from create_notices import generate

def sha(path):
    with path.open('rb') as file:return hashlib.file_digest(file,'sha256').hexdigest()

def publish(rid):
    if rid not in ['win-x64','linux-x64']:raise ValueError('Supported desktop RID required')
    if rid=='linux-x64' and os.name=='nt':raise RuntimeError('Build Linux payload in the owned Linux environment')
    version=ET.parse(ROOT/'src/Directory.Build.props').findtext('.//Version');artifacts=ROOT/'artifacts';artifacts.mkdir(exist_ok=True);(ROOT/'validation').mkdir(exist_ok=True)
    archive=artifacts/(f'MediaHub-{version}-{rid}'+('.zip' if rid=='win-x64' else '.tar.gz'))
    if archive.exists():raise FileExistsError('Refusing to overwrite an existing version artifact: '+str(archive))
    projects=['src/MediaHub.Desktop/MediaHub.Desktop.csproj',*[p.relative_to(ROOT).as_posix() for p in sorted((ROOT/'src/Extensions').glob('*/*.csproj'))]]
    for project in projects:
        label=Path(project).stem
        run(['restore',project,'--locked-mode','--configfile','NuGet.Config','-p:NuGetAudit=false'],rid+'-restore-'+label+'.log')
        run(['build',project,'-c','Release','--no-restore','--disable-build-servers','-m:1'],rid+'-build-'+label+'.log')
    package();target=Path(tempfile.mkdtemp(prefix=f'MediaHub-{version}-{rid}-',dir=artifacts)).resolve();assert target.parent==artifacts.resolve()
    run(['publish','src/MediaHub.Desktop/MediaHub.Desktop.csproj','-c','Release','-r',rid,'--self-contained','true','--no-restore','--disable-build-servers','-p:PublishSingleFile=false','-p:PublishTrimmed=false','-m:1','-o',str(target)],rid+'-publish.log')
    # Only the three explicitly catalogued built-ins, never arbitrary leftovers
    # from an old developer output or a user-installed package directory.
    rows=json.loads((OUTPUT/'extensions/catalog.json').read_text(encoding='utf-8'));catalog=target/'extensions';catalog.mkdir()
    for row in rows:
        source=OUTPUT/'extensions'/row['directory'];manifest=json.loads((source/'manifest.json').read_text(encoding='utf-8'))
        assert sha(source/'manifest.json')==row['manifestSha256'] and sha(source/manifest['assembly'])==row['assemblySha256']
        destination=catalog/row['directory'];destination.mkdir()
        for name in ['manifest.json',manifest['assembly'],Path(manifest['assembly']).stem+'.deps.json']:shutil.copy2(source/name,destination/name)
    shutil.copy2(OUTPUT/'extensions/catalog.json',catalog/'catalog.json');shutil.copy2(ROOT/'LICENSE',target/'LICENSE');generate(target/'assets')
    docs=target/'docs';docs.mkdir()
    for name in ['INSTALL-DESKTOP.md','BACKUP-RESTORE.md','RELEASE-NOTES.md']:shutil.copy2(ROOT/'docs'/name,docs/name)
    if rid=='linux-x64':
        for file in (ROOT/'packaging/linux').iterdir():
            if file.is_file():shutil.copy2(file,target/file.name)
        for name in ['media-hub','install.py','check-dependencies.py','MediaHub.Desktop']:(target/name).chmod(0o755)
        assert (target/'libcoreclr.so').is_file() and not (target/'libvlc').exists()
    else:assert (target/'coreclr.dll').is_file() and (target/'libvlc/win-x64/libvlc.dll').is_file()
    (target/'START.txt').write_text('Media Hub alpha '+version+' | '+rid+' | GPL-3.0-only\n\n'+('Откройте MediaHub.Desktop.exe.' if rid=='win-x64' else 'Запустите ./media-hub; зависимости перечислены в LINUX-README.txt.')+'\n.NET включён. Библиотека первого запуска пуста.\nУстановка: docs/INSTALL-DESKTOP.md; резервирование: docs/BACKUP-RESTORE.md.\nСохраняйте Media, Documents, другие папки загрузки и отдельный профиль при обновлении/удалении. Полностью выходите из трея перед обновлением.\nРасширения/SDK поставляются отдельно. Телефоны WIP.\nЛицензии: LICENSE, assets/CREDITS.html, assets/dependencies.json.\nПодпись/границы/приёмка: docs/RELEASE-NOTES.md.\n',encoding='utf-8')
    files={}
    for file in sorted(target.rglob('*')):
        if file.is_symlink():raise ValueError('Linked payload file')
        if not file.is_file():continue
        relative=file.relative_to(target)
        if any(part.lower() in ['media','documents','profile','profiles','snapshots'] for part in relative.parts) or file.name in ['profile.db','profile.lock','peer-identity.json'] or file.suffix=='.mhbackup':raise ValueError('User data in payload: '+str(relative))
        if file.name=='Avalonia.Headless.dll':raise ValueError('Test renderer in payload')
        files[relative.as_posix()]=sha(file)
    manifest=dict(version=version,rid=rid,selfContained=True,runtime='10.0.12',schema=4,uiApi='1.15',serviceApi='1.11',files=files)
    (target/'publish-manifest.json').write_text(json.dumps(manifest,indent=2)+'\n',encoding='utf-8')
    if rid=='win-x64':
        with zipfile.ZipFile(archive,'x',zipfile.ZIP_DEFLATED) as zipped:
            for file in sorted(target.rglob('*')):
                if file.is_file():zipped.write(file,file.relative_to(target))
    else:
        with tarfile.open(archive,'x:gz') as tar:
            for file in sorted(target.rglob('*')):tar.add(file,arcname=file.relative_to(target),recursive=False)
    report=dict(built=True,testsRun=False,version=version,rid=rid,directory=target.relative_to(ROOT).as_posix(),archive=archive.relative_to(ROOT).as_posix(),sha256=sha(archive),hostSha256=sha(target/'MediaHub.Desktop.dll'),manifestSha256=sha(target/'publish-manifest.json'),runtimeFiles=len(files),scope='Build/package only. Selected scenario ledger and native review are separate acceptance evidence.')
    (ROOT/f'validation/publish-{rid}.json').write_text(json.dumps(report,indent=2)+'\n',encoding='utf-8');return report
if __name__=='__main__':
    import argparse
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('rid',choices=['win-x64','linux-x64']);args=p.parse_args();print(json.dumps(publish(args.rid),indent=2))
