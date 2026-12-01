"""Opt-in public AniLiberty metadata smoke. Not run in offline/reproducible CI."""
import json,subprocess,xml.etree.ElementTree as ET
from build_foundation import ROOT,DOTNET,ENV

if __name__=='__main__':
    result=subprocess.run([str(DOTNET),'tests/MediaHub.Runtime.Tests/bin/Release/net10.0/MediaHub.Runtime.Tests.dll','--aniliberty-live',str(ROOT)],cwd=ROOT,env=ENV,capture_output=True,text=True,encoding='utf-8',timeout=90)
    (ROOT/'validation/stage4-live-run.log').write_text(result.stdout+result.stderr,encoding='utf-8')
    print(result.stdout+result.stderr)
    if result.returncode:raise SystemExit(result.returncode)
    report=json.loads((ROOT/'validation/stage4-aniliberty-live.json').read_text(encoding='utf-8'))
    assert report['passed'] and report['version']==ET.parse(ROOT/'src/Directory.Build.props').findtext('.//Version')
    assert report['searchReturnsRelease'] and report['publicMetadataOnly'] and not report['mediaDownloaded'] and not report['authUsed']
