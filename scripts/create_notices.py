"""Offline dependency inventory and original package license/notice files.
Resolved desktop graph, not a claim that every RID asset is shipped. No tests run.
"""
from pathlib import Path
import hashlib,json,os,re,shutil,xml.etree.ElementTree as ET
ROOT=Path(__file__).resolve().parents[1]
def sha(path):
    with path.open('rb') as file:return hashlib.file_digest(file,'sha256').hexdigest()
def generate(destination):
    destination=Path(destination);destination.mkdir(parents=True,exist_ok=True)
    cache=Path(os.environ.get('NUGET_PACKAGES',ROOT/'build-dotnet/packages'))
    lock=json.loads((ROOT/'src/MediaHub.Desktop/packages.lock.json').read_text(encoding='utf-8'));packages={}
    for target,values in lock['dependencies'].items():
        for name,value in values.items():
            if value.get('type')=='Project':continue
            previous=packages.setdefault(name,dict(version=value['resolved'],contentHash=value.get('contentHash'),targets=[]))
            if previous['version']!=value['resolved']:raise ValueError('Multiple desktop versions of '+name)
            previous['targets'].append(target)
    sources=json.loads((ROOT/'tools/desktop-license-sources.json').read_text(encoding='utf-8'))
    source_files={record['name']:record for record in sources}
    records=[]
    for name,value in sorted(packages.items()):
        package=cache/name.lower()/value['version'];nuspec=next(package.glob('*.nuspec'))
        doc=ET.parse(nuspec)
        for element in doc.iter():element.tag=element.tag.split('}')[-1]
        metadata=doc.find('metadata');license=metadata.find('license');repository=metadata.find('repository')
        if license is None:raise ValueError('Missing package license: '+name)
        folder=destination/'licenses'/(name+'-'+value['version']);folder.mkdir(parents=True,exist_ok=True);notices=[]
        for file in sorted(package.rglob('*')):
            if not file.is_file() or file.is_symlink():continue
            if not re.search(r'licen[cs]e|notice|copying|(?:^|[-_])ofl(?:[._-]|$)',file.name,re.I):continue
            relative=file.relative_to(package);target=folder/relative;target.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(file,target)
            notices.append(dict(file=target.relative_to(destination).as_posix(),sha256=sha(target)))
        alias=None
        if name.startswith('Avalonia') and name!='Avalonia.Angle.Windows.Natives':alias='Avalonia.BuildServices' if name=='Avalonia.BuildServices' else 'Avalonia'
        elif name.startswith('Microsoft.Data.Sqlite') or name.startswith('System.'):alias='DotNet'
        elif name.startswith('SQLitePCLRaw'):alias='SQLitePCLRaw'
        elif name in ['MicroCom.Runtime','Tmds.DBus.Protocol','KillerPdf.Engine']:alias=name
        if alias:
            origin=source_files[alias];source=ROOT/'src/MediaHub.Desktop/Assets/Licenses'/origin['file']
            if sha(source)!=origin['sha256']:raise ValueError('License provenance mismatch: '+alias)
            target=folder/origin['file'];shutil.copy2(source,target);notices.append(dict(file=target.relative_to(destination).as_posix(),sha256=sha(target),source=origin['url']))
        elif name in ['Jint','Acornima']:
            source=ROOT/'src/MediaHub.Desktop/Assets/Licenses'/(name+'-LICENSE.txt');target=folder/source.name;shutil.copy2(source,target);notices.append(dict(file=target.relative_to(destination).as_posix(),sha256=sha(target)))
        elif name.startswith('LibVLCSharp') or name=='VideoLAN.LibVLC.Windows':
            for filename in ['LibVLC-LGPL-2.1.txt','LibVLC-SOURCES.txt']:
                source=ROOT/'src/MediaHub.Desktop/Assets/Licenses'/filename;target=folder/filename;shutil.copy2(source,target);notices.append(dict(file=target.relative_to(destination).as_posix(),sha256=sha(target)))
        if not notices:raise ValueError('No full license/notice files: '+name)
        records.append(dict(name=name,**value,authors=metadata.findtext('authors'),copyright=metadata.findtext('copyright'),licenseType=license.attrib.get('type'),license=license.text,repository=repository.attrib if repository is not None else {},notices=notices))
    report=dict(format=1,scope='Resolved locked desktop NuGet graph; platform/build-only records may have no runtime asset in this RID. .NET runtime notices also ship at package root. Not a vulnerability assessment.',packages=records,licenseSources=sources)
    (destination/'dependencies.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
    shutil.copy2(ROOT/'src/MediaHub.Desktop/Assets/Licenses/CREDITS.html',destination/'CREDITS.html')
    return report
if __name__=='__main__':
    import argparse
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('output',type=Path);args=p.parse_args();print(json.dumps(dict(packages=len(generate(args.output)['packages']),output=str(args.output)),indent=2))
