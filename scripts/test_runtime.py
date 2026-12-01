"""Run runtime/SQLite/lifecycle tests; clean only owned temp data after CLR exit."""
from pathlib import Path
import json,shutil,subprocess,tempfile,xml.etree.ElementTree as ET
from build_foundation import ROOT,DOTNET,ENV

if __name__=='__main__':
    temporary=Path(tempfile.mkdtemp(prefix='mediahub-runtime-tests-')).resolve()
    try:
        result=subprocess.run([str(DOTNET),'tests/MediaHub.Runtime.Tests/bin/Release/net10.0/MediaHub.Runtime.Tests.dll',str(ROOT),str(temporary)],cwd=ROOT,env=ENV,capture_output=True,text=True,encoding='utf-8')
        (ROOT/'validation/runtime-test-run.log').write_text(result.stdout+result.stderr,encoding='utf-8')
        print(result.stdout+result.stderr)
        if result.returncode:raise SystemExit(result.returncode)
        report=json.loads((ROOT/'validation/runtime-tests.json').read_text(encoding='utf-8'))
        assert report['passed'] and all(report['checks'].values()) and report['count']>=17
        assert report['version']==ET.parse(ROOT/'src/Directory.Build.props').findtext('.//Version')
    finally:
        assert temporary.parent==Path(tempfile.gettempdir()).resolve() and temporary.name.startswith('mediahub-runtime-tests-')
        shutil.rmtree(temporary)
