"""Prepare an inspectable source-only Git snapshot; never creates a remote or uploads."""
from pathlib import Path
import hashlib,json,shutil,subprocess,tempfile

ROOT=Path(__file__).resolve().parents[1]
SCRIPTS=['ci.py','build_foundation.py','test_foundation.py','test_runtime.py','test_stage2.py',
         'test_architecture_model.py','validate_design_d.py','publish_windows.py','new_extension.py','prepare_ci_source.py','run_foundation.ps1','test_sources_live.py']

def prepare():
    base=ROOT/'dev-tools';base.mkdir(exist_ok=True)
    target=Path(tempfile.mkdtemp(prefix='ci-stage3-source-',dir=base)).resolve()
    files=set()
    for folder in ['src','tests','design-system','docs']:
        for file in (ROOT/folder).rglob('*'):
            relative=file.relative_to(ROOT)
            if {'bin','obj','__pycache__','session-history'}.intersection(relative.parts):continue
            if file.is_symlink():raise ValueError('Symlink excluded: '+str(relative))
            if file.is_file():files.add(relative)
    files.update(Path(name) for name in ['README.md','LICENSE','MediaHub.slnx','global.json','NuGet.Config','.gitignore','.github/workflows/foundation.yml'])
    files.update(Path('scripts')/name for name in SCRIPTS)
    for name in ['design-d-assets.json','design-d-review.json','design-d-acceptance.json']:files.add(Path('validation')/name)
    review=json.loads((ROOT/'validation/design-d-review.json').read_text(encoding='utf-8'))
    files.update(Path(name) for name in review['screenshots'])
    manifest={}
    for relative in sorted(files):
        source=ROOT/relative
        assert source.resolve().is_relative_to(ROOT)
        if source.is_symlink():raise ValueError('Symlink excluded: '+str(relative))
        dest=target/relative;dest.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(source,dest)
    # Keep generated reports/profiles local, while preserving the explicit HTML evidence.
    with (target/'.gitignore').open('a',encoding='utf-8') as stream:
        stream.write('\n/validation/*\n!/validation/design-d-assets.json\n!/validation/design-d-review.json\n!/validation/design-d-acceptance.json\n!/validation/design-d/\n')
    (target/'CI-SNAPSHOT.md').write_text('Source-only snapshot for Media Hub stage 3 CI.\nNo profiles, legacy probes, hardware reports, SDK/package caches or binaries are included.\nOnly HTML D asset/acceptance/browser fixtures required by validate_design_d.py are retained from local validation.\nLocal session history remains in the original workspace.\n',encoding='utf-8')
    # Recorded asset/source hashes depend on exact bytes, including line endings.
    (target/'.gitattributes').write_text('* -text\n',encoding='utf-8')
    for file in sorted(target.rglob('*')):
        if file.is_file():manifest[file.relative_to(target).as_posix()]=hashlib.sha256(file.read_bytes()).hexdigest()
    def git(*args):return subprocess.check_output(['git',*args],cwd=target,text=True,encoding='utf-8').strip()
    git('init','--initial-branch=main');git('config','core.autocrlf','false');git('config','user.name','Media Hub preparation');git('config','user.email','media-hub@localhost')
    git('add','--all');git('commit','-m','Prepare Windows foundation and CI source snapshot')
    record={'directory':str(target),'commit':git('rev-parse','HEAD'),'tree':git('rev-parse','HEAD^{tree}'),
            'files':manifest,'fileCount':len(manifest),'bytes':sum((target/name).stat().st_size for name in manifest),
            'intendedRemote':'GodRayine/media-hub','intendedVisibility':'private','uploaded':False}
    (ROOT/'validation/stage3-ci-source.json').write_text(json.dumps(record,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
    print(json.dumps({k:v for k,v in record.items() if k!='files'},ensure_ascii=False,indent=2))
    return record

if __name__=='__main__':prepare()
