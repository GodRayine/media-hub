"""Media Hub extension SDK: isolated projects, deterministic packages, host inspection.
Python3.11+; C# modules also need .NET10 SDK. No host source edits or global installs.
"""
from pathlib import Path
import argparse, datetime, hashlib, json, os, re, shutil, subprocess, sys, tempfile, zipfile
import xml.etree.ElementTree as ET

HERE=Path(__file__).resolve().parent
SHARED={'MediaHub.Extensibility.dll','MediaHub.Application.Contracts.dll'}

def fail(message):raise ValueError(message)
def metadata(folder):return json.loads((folder/'manifest.json').read_text(encoding='utf-8-sig'))
def digest(path):
    with path.open('rb') as stream:return hashlib.file_digest(stream,'sha256').hexdigest().upper()
def identifier(value):
    if len(value)>100 or not re.fullmatch(r'[a-z][a-z0-9]*(?:[.-][a-z0-9]+)+',value) or value.startswith('media.'):
        fail('Use a lowercase reverse-domain ID outside reserved media.*, e.g. org.author.notes')
    return value
def safe_name(name):
    if '\\' in name or name.startswith('/') or any(p in ('','..','.') for p in name.split('/')) or any(c in name for c in ':*?"<>|'):
        fail('Unsafe package filename: '+name)
    return name

def new(args):
    extension_id=identifier(args.id);target=Path(args.output).resolve()
    if target.exists():raise FileExistsError('Refusing to overwrite '+str(target))
    if not args.name.strip() or len(args.name)>120 or any(ord(c)<32 for c in args.name):fail('Name must be1–120 printable characters')
    today=datetime.date.today();quarter=(today.month-1)//3+1;start=datetime.date(today.year,1+3*(quarter-1),1)
    version=args.version or f'{today.year}.{quarter}.{1+(today-start).days//7}.1'
    if not re.fullmatch(r'\d+\.\d+(?:\.\d+){0,2}',version):fail('Use a numeric calendar version')
    parent=args.parent
    if parent and (not re.fullmatch(r'[a-z][a-z0-9.-]+:[a-z0-9.-]+',parent) or parent.split(':')[0]==extension_id):fail('Invalid parent section ID')
    kind={'feature':'trusted-feature','portable':'portable-feature','source':'source'}[args.kind]
    assembly='MediaHub.Extension.'+''.join(part.title() for part in re.split('[.-]',extension_id))
    manifest=dict(formatVersion=1,id=extension_id,name=args.name,description='',publisher='',version=version,kind=kind,
        trust='trusted-dotnet' if kind=='trusted-feature' else 'script',platforms=['windows','linux'],license='GPL-3.0-only',
        dependencies=[parent.split(':')[0]] if parent else [],permissions=dict(host=[],networkDomains=[],storage='module-private'))
    source=(HERE/'templates'/('feature.cs' if args.kind=='feature' else args.kind+'.js')).read_text(encoding='utf-8')
    name=json.dumps(args.name,ensure_ascii=False)
    source=source.replace('{{ID}}',extension_id).replace('{{NAME}}',name).replace('{{PARENT}}',parent or extension_id+':section')
    source=source.replace('{{SECTION}}','' if parent else f'        registrar.AddSection(new("{extension_id}:section", {name}, "books", 70));\n')
    if kind=='trusted-feature':
        sdk=Path(args.sdk).resolve() if args.sdk else HERE
        if not all((sdk/'lib'/name).is_file() for name in SHARED):fail('Provide --sdk <exported SDK directory with lib/>')
        manifest.update(apiMajor=1,minApiMinor=3,serviceApiMajor=1,minServiceApiMinor=1,assembly=assembly+'.dll',entryType='GeneratedExtension.Extension')
        project=ET.Element('Project',Sdk='Microsoft.NET.Sdk');properties=ET.SubElement(project,'PropertyGroup')
        for key,value in dict(TargetFramework='net10.0',ImplicitUsings='enable',Nullable='enable',Version=version,EnableDynamicLoading='true',TreatWarningsAsErrors='true',RestorePackagesWithLockFile='true').items():ET.SubElement(properties,key).text=value
        try:location=os.path.relpath(sdk,target).replace('\\','/')
        except ValueError:location=sdk.as_posix()
        ET.SubElement(properties,'MediaHubSdkDir',Condition="'$(MediaHubSdkDir)' == ''").text=location
        references=ET.SubElement(project,'ItemGroup')
        for name in sorted(SHARED):
            reference=ET.SubElement(references,'Reference',Include=Path(name).stem);ET.SubElement(reference,'HintPath').text='$(MediaHubSdkDir)/lib/'+name;ET.SubElement(reference,'Private').text='false'
    else:
        manifest.update(api=dict(major=1,minMinor=1 if kind=='portable-feature' else 0),serviceApiMajor=1,minServiceApiMinor=1,entry='main.js')
        if parent:manifest['section']=parent
        if kind=='source':
            manifest.update(section='media.video:section',dependencies=['media.video'],minServiceApiMinor=11,capabilities=['search','release','download-options'])
            manifest['permissions'].update(host=[dict(right='SourceHttp',scope=extension_id),dict(right='OpenExternalLink',scope='web')],networkDomains=['archive.org'])
    # All validation completes before creating anything; a failed scaffold leaves no partial project.
    target.mkdir(parents=True)
    if kind=='trusted-feature':
        ET.indent(project,space='  ');ET.ElementTree(project).write(target/(assembly+'.csproj'),encoding='utf-8',xml_declaration=False)
    (target/('Extension.cs' if kind=='trusted-feature' else 'main.js')).write_text(source,encoding='utf-8')
    (target/'manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
    shutil.copy2(HERE/'LICENSE',target/'LICENSE')
    if (HERE/'AGENTS.md').is_file():shutil.copy2(HERE/'AGENTS.md',target/'AGENTS.md')
    readme='# '+args.name+'\n\nОтдельное расширение Media Hub: `'+kind+'`.\n\nПрочитайте GUIDE.md и AI-GUIDE.md из SDK, затем локальный AGENTS.md. Собирайте и упаковывайте из этой папки. В исходники основного приложения ничего не добавляется.\n'
    if kind=='source':readme+='\nПример обращается к Internet Archive только после явного поиска. Это необязательный адаптер: замените request/parse и точные networkDomains своим источником.\n'
    else:readme+='\nРабочий пример: заметка с сохранением, отменой изменений и восстановлением после перезапуска. Данные принадлежат только этому расширению.\n'
    (target/'README.md').write_text(readme,encoding='utf-8')
    print(target)

def pack(args):
    folder=Path(args.project).resolve();manifest=metadata(folder);identifier(manifest['id'])
    native=manifest['kind']=='trusted-feature';extension='.mhsource' if manifest['kind']=='source' else '.mhfeature'
    output=Path(args.output).resolve()
    if output.suffix.lower()!=extension:fail('Output extension must be '+extension)
    if output.exists() and not args.replace:raise FileExistsError('Use a new output path or explicit --replace')
    files={'manifest.json':folder/'manifest.json','LICENSE':folder/'LICENSE'}
    if native:
        build=Path(args.build_output).resolve() if args.build_output else folder/'bin/Release/net10.0'
        entry=build/manifest['assembly']
        if not entry.is_file():fail('Build the C# project in Release, or provide --build-output')
        for file in sorted(build.rglob('*')):
            if file.is_symlink():fail('Linked build files are forbidden')
            if file.is_file() and file.name not in SHARED and file.suffix.lower() not in ('.pdb','.xml'):
                relative=file.relative_to(build).as_posix()
                if relative in files:fail('Build output collides with package metadata')
                files[relative]=file
    else:files[manifest['entry']]=folder/manifest['entry']
    for relative in manifest.get('assets',{}).values():files[safe_name(relative)]=folder/relative
    for file in sorted((folder/'licenses').glob('*.txt')):files['licenses/'+file.name]=file
    if args.include_source:
        for pattern in ['*.cs','*.csproj','*.js','README.md']:
            for file in folder.glob(pattern):files['source/'+file.name]=file
    inventory={}
    for name,file in files.items():
        safe_name(name)
        if file.is_symlink() or not file.is_file() or file.stat().st_size>64*1024*1024:fail('Missing/linked/oversized file: '+str(file))
        inventory[name]=digest(file)
    expanded=sum(file.stat().st_size for file in files.values())
    if len(files)>=4096 or expanded>256*1024*1024:fail('Package exceeds file/expanded limits')
    output.parent.mkdir(parents=True,exist_ok=True)
    handle,temp=tempfile.mkstemp(prefix='mh-package-',suffix=extension,dir=output.parent);os.close(handle);temp=Path(temp)
    try:
        with zipfile.ZipFile(temp,'w',zipfile.ZIP_DEFLATED,compresslevel=9) as archive:
            for name,file in sorted(files.items()):
                info=zipfile.ZipInfo(name,date_time=(2026,1,1,0,0,0));info.compress_type=zipfile.ZIP_DEFLATED;info.external_attr=0o100644<<16;archive.writestr(info,file.read_bytes())
            info=zipfile.ZipInfo('files.sha256.json',date_time=(2026,1,1,0,0,0));info.compress_type=zipfile.ZIP_DEFLATED;info.external_attr=0o100644<<16;archive.writestr(info,json.dumps(inventory,sort_keys=True,indent=2)+'\n')
        with zipfile.ZipFile(temp) as archive:
            if temp.stat().st_size>64*1024*1024 or any(e.file_size>max(1,e.compress_size)*100 for e in archive.infolist()):fail('Archive exceeds64MiB or100:1 expansion ratio')
        if output.exists() and not args.replace:raise FileExistsError(output)
        os.replace(temp,output)
    finally:
        if temp.exists():temp.unlink()
    print(json.dumps(dict(package=str(output),sha256=digest(output),files=len(files),expandedBytes=expanded),indent=2))

def inspect(args):
    app=Path(args.app).resolve()
    if app.is_dir():app=app/('MediaHub.Desktop.exe' if os.name=='nt' else 'MediaHub.Desktop')
    report=Path(args.report).resolve();report.parent.mkdir(parents=True,exist_ok=True)
    environment=os.environ.copy();environment.setdefault('DOTNET_ROOT',str(app.parent))
    result=subprocess.run([str(app),'--extensions','inspect','--package',str(Path(args.package).resolve()),'--report',str(report)],env=environment,capture_output=True,timeout=60)
    if not report.is_file():fail('Host did not produce an inspection report; exit '+str(result.returncode))
    print(report.read_text(encoding='utf-8'));raise SystemExit(result.returncode)

def export(args):
    app=Path(args.app).resolve();target=Path(args.output).resolve()
    if target.exists():raise FileExistsError(target)
    if not all((app/name).is_file() for name in SHARED):fail('App directory must contain the two SDK contract DLLs')
    target.mkdir(parents=True);(target/'lib').mkdir()
    for name in SHARED:shutil.copy2(app/name,target/'lib'/name)
    for name in ['mediahub_extension.py','LICENSE','AGENTS.md']:
        if (HERE/name).is_file():shutil.copy2(HERE/name,target/name)
    shutil.copytree(HERE/'templates',target/'templates')
    repository=HERE.parents[1]
    if (repository/'docs/extensions').is_dir():
        for file in (repository/'docs/extensions').glob('*.md'):
            text=file.read_text(encoding='utf-8').replace('../../src/','api-source/').replace('../../tools/extension-sdk/','').replace('../architecture/','architecture/').replace('../design/STYLE-GUIDE.md','design/STYLE-GUIDE.md').replace('../../design-system/media-hub/typography.json','design/typography.json')
            (target/file.name).write_text(text,encoding='utf-8')
        shutil.copytree(repository/'docs/extensions/history',target/'history')
        (target/'architecture').mkdir();(target/'design').mkdir()
        for name in ['PORTABLE-UI.md','SECURITY.md','CONTRACTS.md','PORTS.md','SYNC.md']:
            text=(repository/'docs/architecture'/name).read_text(encoding='utf-8').replace('../extensions/','../').replace('../../src/','../api-source/')
            text=text.replace('[этап9.PC](STAGE9-DESKTOP-COMPLETION.md)','этап9.PC (отчёт находится в основном репозитории)')
            (target/'architecture'/name).write_text(text,encoding='utf-8')
        style=(repository/'docs/design/STYLE-GUIDE.md').read_text(encoding='utf-8').replace('../../design-system/media-hub/','').replace('../../src/','../api-source/').replace('../../validation/typography-font-assets.json','font-assets.json')
        (target/'design/STYLE-GUIDE.md').write_text(style,encoding='utf-8')
        for name in ['typography.json','direction-e.json']:shutil.copy2(repository/'design-system/media-hub'/name,target/'design'/name)
        master=(repository/'design-system/media-hub/MASTER.md').read_text(encoding='utf-8').replace('../../docs/design/STYLE-GUIDE.md','STYLE-GUIDE.md')
        (target/'design/MASTER.md').write_text(master,encoding='utf-8')
        font_files=[repository/'docs/design/direction-d/assets/GolosText-wght.ttf',*sorted((repository/'src/MediaHub.Desktop/Assets/Fonts').glob('*.ttf'))]
        (target/'design/font-assets.json').write_text(json.dumps(dict(scope='Source asset inventory; not a runtime font-resolution test',files=[dict(name=f.name,sha256=digest(f)) for f in font_files]),indent=2),encoding='utf-8')
        api=target/'api-source';api.mkdir()
        shutil.copy2(repository/'src/Directory.Build.props',api/'Directory.Build.props')
        for folder in ['MediaHub.Extensibility','MediaHub.Application.Contracts','MediaHub.Hosting']:
            destination=api/folder;destination.mkdir()
            for pattern in ['*.cs','*.csproj','packages.lock.json']:
                for file in (repository/'src'/folder).glob(pattern):shutil.copy2(file,destination/file.name)
        (api/'MediaHub.Desktop').mkdir();shutil.copy2(repository/'src/MediaHub.Desktop/Typography.cs',api/'MediaHub.Desktop/Typography.cs')
    else:
        # Re-exporting an installed SDK retains the same complete reference set.
        for file in HERE.glob('*.md'):shutil.copy2(file,target/file.name)
        for folder in ['docs','history','architecture','design','api-source']:
            if (HERE/folder).is_dir():shutil.copytree(HERE/folder,target/folder)
    # Architecture/design references retain their historical prose, but do not
    # expose dead local links to reports that are outside this standalone SDK.
    references=[*(target/'architecture').glob('*.md')]
    if (target/'design/MASTER.md').is_file():references.append(target/'design/MASTER.md')
    for file in references:
        def link(match):
            address=match.group(2).split('#',1)[0]
            if address and not re.match(r'[A-Za-z]+:',address) and not (file.parent/address).exists():return match.group(1)+' (справка основного репозитория: `'+address+'`)'
            return match.group(0)
        file.write_text(re.sub(r'\[([^\]]+)\]\(([^)]+)\)',link,file.read_text(encoding='utf-8')),encoding='utf-8')
    version=ET.parse(repository/'src/Directory.Build.props').findtext('.//Version') if (repository/'src/Directory.Build.props').is_file() else json.loads((HERE/'sdk.json').read_text())['version']
    (target/'sdk.json').write_text(json.dumps(dict(formatVersion=1,version=version,uiApi='1.15',serviceApi='1.11',targetFramework='net10.0',platforms=['windows','linux'],contracts={name:digest(target/'lib'/name) for name in sorted(SHARED)}),indent=2)+'\n',encoding='utf-8')
    print(target)

def main():
    parser=argparse.ArgumentParser(description=__doc__);commands=parser.add_subparsers(dest='command',required=True)
    create=commands.add_parser('new');create.add_argument('--kind',choices=['feature','portable','source'],required=True);create.add_argument('--id',required=True);create.add_argument('--name',required=True);create.add_argument('--output',required=True);create.add_argument('--sdk');create.add_argument('--version');create.add_argument('--parent');create.set_defaults(run=new)
    package=commands.add_parser('pack');package.add_argument('--project',required=True);package.add_argument('--output',required=True);package.add_argument('--build-output');package.add_argument('--include-source',action='store_true');package.add_argument('--replace',action='store_true');package.set_defaults(run=pack)
    check=commands.add_parser('inspect');check.add_argument('--app',required=True);check.add_argument('--package',required=True);check.add_argument('--report',required=True);check.set_defaults(run=inspect)
    sdk=commands.add_parser('export-sdk');sdk.add_argument('--app',required=True);sdk.add_argument('--output',required=True);sdk.set_defaults(run=export)
    args=parser.parse_args();args.run(args)
if __name__=='__main__':
    try:main()
    except (ValueError,OSError,KeyError,subprocess.TimeoutExpired) as error:print(str(error),file=sys.stderr);raise SystemExit(2)
