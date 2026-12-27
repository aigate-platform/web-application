"""Check original fixture formats, file identifiers and FileInfo DTOs."""
import argparse
import hashlib
import json
from pathlib import Path
from uuid import UUID
import csv
import yaml
from jsonschema import Draft202012Validator, FormatChecker
from PIL import Image
from docx import Document
from openpyxl import load_workbook
from pypdf import PdfReader

ROOT = Path(__file__).parent
p=argparse.ArgumentParser();p.add_argument('--spec',type=Path,default=ROOT.parents[1]/'api/public-api.yaml');args=p.parse_args()
spec=yaml.safe_load(args.spec.read_text())
validator=Draft202012Validator({'$ref':'#/components/schemas/FileInfo','components':spec['components']},format_checker=FormatChecker())
manifest=json.loads((ROOT/'files-manifest.json').read_text()); stubs=json.loads((ROOT/'file-stubs.json').read_text())
assert len(manifest)==len(stubs)==12
assert len({m['file_id'] for m in manifest})==12
assert len({m['path'] for m in manifest})==12
seed=json.loads((ROOT.parent/'LK-14A/seed-data.json').read_text())
for entry in manifest:
    assert str(UUID(entry['file_id']))==entry['file_id']
    fp=ROOT/entry['path']; raw=fp.read_bytes(); ext=fp.suffix.lower()
    assert fp.name==entry['filename'] and len(raw)==entry['size_bytes'] and hashlib.sha256(raw).hexdigest()==entry['sha256']
    assert any(c['chat_id']==entry['chat_id'] and c['personal_owner_id']==entry['owner_id'] for c in seed['chats'])
    if ext in ('.txt','.md'): assert raw.decode('utf-8').strip()
    elif ext=='.csv': assert len(list(csv.reader(raw.decode('utf-8').splitlines())))==3
    elif ext=='.docx': assert Document(fp).paragraphs[0].text
    elif ext=='.xlsx': assert load_workbook(fp,read_only=True).active['B2'].value==2
    elif ext=='.pdf':
        reader=PdfReader(fp);assert len(reader.pages)==1
        text=reader.pages[0].extract_text().strip()
        assert bool(text)==(fp.name!='scan.pdf')
        if fp.name=='scan.pdf': assert len(reader.pages[0].images)>0
    elif ext in ('.png','.jpg','.jpeg'):
        with Image.open(fp) as image: assert image.format==('PNG' if ext=='.png' else 'JPEG');image.verify()
    else: raise AssertionError(ext)
    stub=next(s for s in stubs if s['path']==entry['path']); assert stub['upload_status']==201
    responses=[stub['upload_response'],*stub['get_file_responses']]
    assert [r['text_status'] for r in responses]==['uploaded','queued','processing','ready']
    for response in responses+([stub['alternative_failed_response']] if 'alternative_failed_response' in stub else []):
        validator.validate(response)
        for k in ('file_id','filename','size_bytes','media_type'): assert response[k]==entry[k]
    if fp.name=='scan.pdf': assert responses[2]['text_stage']=='ocr' and stub['alternative_failed_response']['text_status']=='failed'
assert {Path(m['path']).suffix for m in manifest}=={'.txt','.md','.csv','.docx','.xlsx','.pdf','.png','.jpg','.jpeg'}
dup=[m for m in manifest if m['filename']=='same-name.txt'];assert len(dup)==2 and dup[0]['sha256']!=dup[1]['sha256'] and dup[0]['file_id']!=dup[1]['file_id']
print('PASS: 12 real files, 12 distinct IDs and hashes, matching DTOs, OCR-only PDF and same-name originals. No live upload.')
