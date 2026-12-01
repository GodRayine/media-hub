"""Generate a compilable API1 trusted extension. Existing directories are never overwritten."""
from pathlib import Path
import argparse,json,os,re,xml.etree.ElementTree as ET

ROOT=Path(__file__).resolve().parents[1]

def generate(extension_id,name,parent=None,output=None):
    if not re.fullmatch(r'[a-z][a-z0-9]*(?:[.-][a-z0-9]+)+',extension_id):raise ValueError('Use a dotted lowercase extension ID')
    if not name.strip():raise ValueError('Display name is required')
    if parent and not re.fullmatch(r'[a-z][a-z0-9]*(?:[.-][a-z0-9]+)+:[a-z0-9-]+',parent):raise ValueError('Invalid parent section ID')
    folder=Path(output).resolve() if output else ROOT/'src/Extensions'/extension_id
    if folder.exists():raise FileExistsError('Refusing to overwrite '+str(folder))
    assembly='MediaHub.Extensions.'+''.join(word.title() for word in re.split('[.-]',extension_id))
    version=ET.parse(ROOT/'src/Directory.Build.props').findtext('.//Version')
    reference=os.path.relpath(ROOT/'src/MediaHub.Extensibility/MediaHub.Extensibility.csproj',folder).replace('\\','/')
    section=parent or extension_id+':section'
    literal=lambda s:json.dumps(s,ensure_ascii=False)
    section_line='' if parent else f'        r.AddSection(new({literal(section)}, {literal(name)}, "books", 50));\n'
    source=f'''using MediaHub.Extensibility;
using static MediaHub.Extensibility.V;
namespace GeneratedExtension;

public sealed class Extension : IExtension {{
    public void Register(IExtensionRegistrar r) {{
{section_line}        r.AddPage(new("{extension_id}:home", "{section}", {literal(name)}, context => Column(
            Text({literal(name)}, "h1"),
            Text("Расширение подключено через API 1.0.", "muted"),
            Button("Проверить действие", () => context.Notify("Действие расширения выполнено")))));
        r.AddNavigation(new("{extension_id}:navigation", "{section}", "{extension_id}:home", {literal(name)}, 50));
    }}
}}
'''
    project=f'''<Project Sdk="Microsoft.NET.Sdk">
 <PropertyGroup><TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable><Version>{version}</Version><EnableDynamicLoading>true</EnableDynamicLoading><RestorePackagesWithLockFile>true</RestorePackagesWithLockFile><TreatWarningsAsErrors>true</TreatWarningsAsErrors></PropertyGroup>
 <ItemGroup><ProjectReference Include="{reference}" /></ItemGroup>
</Project>
'''
    manifest={'id':extension_id,'name':name,'version':version,'apiMajor':1,'minApiMinor':0,'assembly':assembly+'.dll','entryType':'GeneratedExtension.Extension','dependencies':[parent.split(':')[0]] if parent else [],'platforms':['windows','linux'],'license':'GPL-3.0-only','trust':'trusted-dotnet'}
    folder.mkdir(parents=True)
    (folder/(assembly+'.csproj')).write_text(project,encoding='utf-8')
    (folder/'Extension.cs').write_text(source,encoding='utf-8')
    (folder/'manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
    if not output:
        solution=ROOT/'MediaHub.slnx';tree=ET.parse(solution)
        ET.SubElement(tree.getroot(),'Project',Path=str((folder/(assembly+'.csproj')).relative_to(ROOT)).replace('\\','/'))
        ET.indent(tree,space='  ');tree.write(solution,encoding='unicode')
    return folder

if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--id',required=True);parser.add_argument('--name',required=True)
    parser.add_argument('--parent',help='Existing section ID for a feature extension, e.g. media.video:section')
    parser.add_argument('--output',help='Isolated output directory; does not add to solution/catalog')
    args=parser.parse_args()
    print(generate(args.id,args.name,args.parent,args.output))
