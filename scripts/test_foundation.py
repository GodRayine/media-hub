"""Run real DLL and registry tests; remove only this run's verified temp folder after CLR exit."""
from pathlib import Path
import json,os,shutil,subprocess,tempfile
from build_foundation import ROOT,DOTNET,ENV,run
from new_extension import generate

if __name__=='__main__':
    sample=ROOT/'dev-tools/generated-extension-smoke'
    if not sample.exists():generate('sample.notes','Заметки',output=sample)
    project=str((sample/'MediaHub.Extensions.SampleNotes.csproj').relative_to(ROOT))
    run(['restore',project,'--configfile','NuGet.Config','--packages','build-dotnet/packages','-p:NuGetAudit=false'],'foundation-generator-restore.log')
    run(['build',project,'-c','Release','--no-restore','--disable-build-servers'],'foundation-generator-build.log')
    run(['build','tests/MediaHub.Foundation.Tests/MediaHub.Foundation.Tests.csproj','-c','Release','--no-restore','--disable-build-servers'],'foundation-test-build.log')
    temporary=Path(tempfile.mkdtemp(prefix='mediahub-foundation-tests-')).resolve()
    try:
        result=subprocess.run([str(DOTNET),'tests/MediaHub.Foundation.Tests/bin/Release/net10.0/MediaHub.Foundation.Tests.dll','src/MediaHub.Desktop/bin/Release/net10.0/extensions',str(sample),str(temporary)],cwd=ROOT,env=ENV,capture_output=True,text=True,encoding='utf-8')
        if result.returncode:
            (ROOT/'validation/foundation-tests-failed.log').write_text(result.stdout+result.stderr,encoding='utf-8')
            raise RuntimeError(result.stderr or result.stdout)
        report=json.loads(result.stdout)
        assert report['passed'] and all(report['checks'].values())
        (ROOT/'validation/foundation-tests.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
        print(json.dumps({'passed':True,'checks':report['count']},ensure_ascii=False))
    finally:
        assert temporary.parent==Path(tempfile.gettempdir()).resolve() and temporary.name.startswith('mediahub-foundation-tests-')
        shutil.rmtree(temporary)
