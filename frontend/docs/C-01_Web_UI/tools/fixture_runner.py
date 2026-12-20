"""Local synthetic fixture validator / single-case HTTP stub. NOT a service implementation."""
import argparse,json,re,pathlib,sys
from http.server import BaseHTTPRequestHandler,ThreadingHTTPServer
from urllib.parse import urlsplit
import yaml
from jsonschema import Draft202012Validator,RefResolver,FormatChecker
ROOT=pathlib.Path(__file__).resolve().parents[1]
PUBLIC_SPEC=ROOT.parents[2]/'docs/api/public-api.yaml'
DATA=json.loads((ROOT/'fixtures/http-cases.json').read_text(encoding='utf-8'))
def load(c):
 path=PUBLIC_SPEC if c['spec']==PUBLIC_SPEC.name else ROOT/'appendices/openapi'/c['spec']
 d=yaml.load(path.read_text(encoding='utf-8'),Loader=getattr(yaml,'CSafeLoader',yaml.SafeLoader)); op=d['paths'][c['path_template']][c['method'].lower()];return d,op
def check(d,s,v):
 Draft202012Validator(s,resolver=RefResolver.from_schema(d),format_checker=FormatChecker()).validate(v)
def validate(c):
 d,o=load(c)
 if 'request_json' in c:check(d,o['requestBody']['content']['application/json']['schema'],c['request_json'])
 if 'multipart' in c:
  check(d,o['requestBody']['content']['multipart/form-data']['schema'],c['multipart'])
  assert (ROOT/'fixtures'/c['multipart']['image']).is_file()
 if 'response_json' in c:check(d,o['responses'][str(c['status'])]['content']['application/json']['schema'],c['response_json'])
 return o

def serve(c,port):
 o=validate(c)
 if 'multipart' in c:raise SystemExit('Multipart fixture: use your native test client; this JSON stub does not parse multipart.')
 path=('/api/v1' if c['spec']=='public-api.yaml' else '')+c['path_template']
 pattern=re.sub(r'\\\{[^}]+\\\}',r'[^/]+',re.escape(path))
 class Handler(BaseHTTPRequestHandler):
  def log_message(self,*a):pass
  def handle_case(self):
   if self.command!=c['method'] or not re.fullmatch(pattern,urlsplit(self.path).path):return self.reply(404,{'error':'fixture route not configured'})
   self.server.calls+=1
   print(f"fixture={c['id']} calls={self.server.calls}",flush=True)
   for p in o.get('parameters',[]):
    if p.get('in')=='header' and p.get('required') and not self.headers.get(p['name']):return self.reply(400,{'error':'required fixture header absent'})
   if 'request_json' in c:
    try:
     n=int(self.headers.get('Content-Length','0'));assert 0<n<=1048576
     body=json.loads(self.rfile.read(n));assert body==c['request_json']
    except Exception:return self.reply(400,{'error':'fixture body differs'})
   self.reply(c['status'],c.get('response_json'))
  def reply(self,status,data):
   b=json.dumps(data,ensure_ascii=False).encode();self.send_response(status);self.send_header('Content-Type','application/json');self.send_header('Content-Length',str(len(b)));self.end_headers();self.wfile.write(b)
  do_GET=do_POST=do_PATCH=do_DELETE=do_PUT=handle_case
 server=ThreadingHTTPServer(('127.0.0.1',port),Handler);server.calls=0
 print(f'Local test-only stub: {c["id"]} http://127.0.0.1:{port}{path}',flush=True);server.serve_forever()
if __name__=='__main__':
 p=argparse.ArgumentParser();p.add_argument('--serve',choices=[c['id'] for c in DATA]);p.add_argument('--port',type=int,default=18080);a=p.parse_args()
 if a.serve:serve(next(c for c in DATA if c['id']==a.serve),a.port)
 else:
  for c in DATA:validate(c)
  print(f'PASS: {len(DATA)} fixture cases; schema shape only, no service execution')
