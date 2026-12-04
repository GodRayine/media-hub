"""Compile an exact manifest payload with project-local Inno Setup; never package user Media."""
from pathlib import Path
import argparse,hashlib,json,os,subprocess,tempfile
ROOT=Path(__file__).resolve().parents[1]
def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest()
def build(report_path,compiler=None):
    report=json.loads(report_path.read_text(encoding='utf-8-sig'));assert report.get('built') or report.get('passed')
    payload=(ROOT/report['directory']).resolve();assert payload.is_relative_to((ROOT/'artifacts').resolve())
    manifest_path=payload/'publish-manifest.json';assert sha(manifest_path)==report['manifestSha256']
    manifest=json.loads(manifest_path.read_text(encoding='utf-8'));version=manifest['version'];assert version==report['version']
    files=dict(manifest['files']);files['publish-manifest.json']=sha(manifest_path)
    folder=Path(tempfile.mkdtemp(prefix='installer-',dir=ROOT/'dev-tools/downloads'))
    lines=[]
    for relative,digest in files.items():
        path=(payload/relative).resolve();assert path.is_relative_to(payload) and not path.is_symlink() and sha(path)==digest
        assert not any(part.lower() in ['media','profile','profiles'] for part in Path(relative).parts)
        destination='{app}'+('\\'+str(Path(relative).parent).replace('/','\\') if str(Path(relative).parent)!='.' else '')
        assert '"' not in str(path) and '"' not in destination
        lines.append(f'Source: "{path}"; DestDir: "{destination}"; Flags: ignoreversion')
    file_list=folder/'files.iss';file_list.write_text('\n'.join(lines)+'\n',encoding='utf-8-sig')
    compiler=Path(compiler or os.environ.get('MEDIAHUB_ISCC') or ROOT/'dev-tools/inno-setup-7.1.1/ISCC.exe')
    output=ROOT/'artifacts'
    with (folder/'compile.log').open('w',encoding='utf-8') as log:
        subprocess.run([str(compiler),'/Qp',f'/DPayload={payload}',f'/DVersion={version}',f'/DOutput={output}',f'/DSourceRoot={ROOT}',f'/DFilesList={file_list}',str(ROOT/'packaging/windows/setup.iss')],check=True,cwd=ROOT,stdout=log,stderr=subprocess.STDOUT)
    setup=output/f'MediaHub-{version}-win-x64-setup.exe'
    result={'built':True,'testsRun':False,'version':version,'setup':setup.relative_to(ROOT).as_posix(),'sha256':sha(setup),'payloadManifestSha256':sha(manifest_path),'payloadFiles':len(files),'compiler':str(compiler),'compileLog':(folder/'compile.log').relative_to(ROOT).as_posix(),'scope':'Unsigned per-user installer; exact manifest payload. Build only; install/upgrade/uninstall acceptance is recorded separately.'}
    (ROOT/f'validation/installer-{version}.json').write_text(json.dumps(result,indent=2)+'\n',encoding='utf-8')
    return result
if __name__=='__main__':
    parser=argparse.ArgumentParser();parser.add_argument('--report',type=Path,default=ROOT/'validation/publish-win-x64.json');parser.add_argument('--compiler');args=parser.parse_args();print(json.dumps(build(args.report,args.compiler),indent=2))
