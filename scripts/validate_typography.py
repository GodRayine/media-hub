"""Verify the delivered type system and its real renderer evidence."""
from pathlib import Path
import hashlib,json,re,xml.etree.ElementTree as ET
from PIL import Image

ROOT=Path(__file__).resolve().parents[1]
DIGEST=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()

def validate():
    checks={};version=ET.parse(ROOT/'src/Directory.Build.props').findtext('.//Version')
    catalog=json.loads((ROOT/'design-system/media-hub/typography.json').read_text(encoding='utf-8'))
    assert len(catalog['families'])==2
    for role,token in catalog['roles'].items():
        assert token['family'] in catalog['families'] and token['size']>=12 and token['lineHeight']>=token['size']
    checks['two_families_and_semantic_role_catalog']=True
    manifest=json.loads((ROOT/'validation/typography-font-assets.json').read_text(encoding='utf-8'))
    for file in manifest['files']:assert DIGEST(ROOT/file['path'])==file['sha256']
    assert manifest['cyrillic_latin_digits_punctuation_complete']
    out=ROOT/'src/MediaHub.Desktop/bin/Release/net10.0'
    assert (out/'assets/Literata-OFL.txt').exists() and 'Literata' in (out/'assets/CREDITS.html').read_text(encoding='utf-8')
    checks['pinned_font_hashes_unicode_and_shipped_license']=True
    tests=json.loads((ROOT/'validation/stage2-tests.json').read_text(encoding='utf-8'))
    assert tests['version']==version and tests['passed'] and tests['count']>=29 and len(tests['layoutCases'])==304
    assert tests['checks']['embedded_typefaces_resolve_cyrillic_without_system_fallback']
    assert tests['checks']['tabular_time_values_do_not_shift_width']
    assert tests['checks']['reading_measure_and_line_spacing_scale_together']
    assert tests['checks']['portable_type_roles_require_minor_one']
    assert tests['checks']['button_captions_remain_vertically_centered_across_roles_and_scales']
    assert tests['checks']['integrated_chrome_reserves_header_space_and_survives_modal']
    checks['real_fonts_shaping_reading_scale_and_layout_tests']=True
    guide=ROOT/'docs/design/STYLE-GUIDE.md';assert guide.stat().st_size>8000
    for target in re.findall(r'\]\(([^)]+)\)',guide.read_text(encoding='utf-8')):
        if '://' not in target:assert (guide.parent/target).exists(),target
    checks['developer_rules_examples_and_links']=True
    native=json.loads((ROOT/'validation/typography-native-review.json').read_text(encoding='utf-8'))
    assert native['passed'] and native['version']==version and all(native['observed'].values())
    assert native['host_assembly_sha256']==DIGEST(out/'MediaHub.Desktop.dll')
    for name,item in native['screenshots'].items():
        path=ROOT/name;assert DIGEST(path)==item['sha256']
        with Image.open(path) as im:assert im.convert('RGBA').getchannel('A').getextrema()==(255,255)
    checks['current_windows_visual_review_and_exports']=True
    result={'passed':True,'version':version,'checks':checks,'layout_cases':304,'ui_and_contract_checks':tests['count'],'scope':'D.1 typography/style rules; no media/backend or Android runtime claim'}
    (ROOT/'validation/typography-check.json').write_text(json.dumps(result,ensure_ascii=False,indent=2)+'\n',encoding='utf-8');return result

if __name__=='__main__':print(json.dumps(validate(),ensure_ascii=False,indent=2))
