"""Run compiled design/contract checks. Headless is not Android runtime evidence."""
from pathlib import Path
import json,subprocess,xml.etree.ElementTree as ET
from build_foundation import ROOT,DOTNET,ENV

if __name__=='__main__':
    result=subprocess.run([str(DOTNET),'tests/MediaHub.Design.Tests/bin/Release/net10.0/MediaHub.Design.Tests.dll',str(ROOT)],cwd=ROOT,env=ENV,capture_output=True,text=True,encoding='utf-8')
    (ROOT/'validation/stage2-test-run.log').write_text(result.stdout+result.stderr,encoding='utf-8')
    print(result.stdout+result.stderr)
    if result.returncode:raise SystemExit(result.returncode)
    report=json.loads((ROOT/'validation/stage2-tests.json').read_text(encoding='utf-8'))
    assert report['passed'] and all(report['checks'].values())
    assert report['version']==ET.parse(ROOT/'src/Directory.Build.props').findtext('.//Version'), 'Stale test binary/report'
