"""Explicit desktop build/package gate; no hidden historical functional suites.
Functional acceptance is the per-stage ledger, never inferred from this build.
"""
from pathlib import Path
import argparse,hashlib,json,shutil,subprocess,sys
from publish_desktop import publish,ROOT

def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--rid',required=True,choices=['win-x64','linux-x64'])
    args=parser.parse_args();report=publish(args.rid)
    app=ROOT/report['directory'];manifest=json.loads((app/'publish-manifest.json').read_text())
    for relative,digest in manifest['files'].items():
        path=app/relative
        if path.is_symlink() or not path.resolve().is_relative_to(app.resolve()):raise ValueError('Unsafe payload')
        with path.open('rb') as file:actual=hashlib.file_digest(file,'sha256').hexdigest()
        if actual!=digest:raise ValueError('Payload changed: '+relative)
    sdk=ROOT/'artifacts'/('MediaHub-SDK-'+report['version']+'-'+args.rid)
    subprocess.run([sys.executable,str(ROOT/'tools/extension-sdk/mediahub_extension.py'),'export-sdk','--app',str(app),'--output',str(sdk)],check=True,cwd=ROOT)
    sdkzip=shutil.make_archive(str(sdk),'zip',sdk)
    destination=ROOT/'validation/ci';destination.mkdir(parents=True,exist_ok=True)
    result=dict(built=True,testsRun=False,rid=args.rid,version=report['version'],commit=subprocess.check_output(['git','rev-parse','HEAD'],cwd=ROOT,text=True).strip(),publish=report,sdkArchive=Path(sdkzip).relative_to(ROOT).as_posix(),functionalExecutions=0,scope='Locked desktop build, exact payload/license inventory and standalone SDK export. Native scenarios, install/recovery, performance and security acceptance are separate per-stage evidence; no historical full runners invoked.')
    (destination/('build-'+args.rid+'.json')).write_text(json.dumps(result,indent=2)+'\n',encoding='utf-8');print(json.dumps(result,indent=2))
if __name__=='__main__':main()
