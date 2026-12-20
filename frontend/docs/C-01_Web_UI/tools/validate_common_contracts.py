"""Synthetic contract shape tests. No network, no real provider credentials or service execution."""
import json,pathlib,yaml
from jsonschema import Draft202012Validator,RefResolver,FormatChecker
ROOT=pathlib.Path(__file__).resolve().parents[1]
A=ROOT/'appendices'
PUBLIC_SPEC=ROOT.parents[2]/'docs/api/public-api.yaml'
def read(p):return json.loads(p.read_text(encoding='utf-8'))
def valid(d,s,v):return Draft202012Validator(s,resolver=RefResolver.from_schema(d),format_checker=FormatChecker()).is_valid(v)
def main():
 specs={p.name:yaml.load(p.read_text(encoding='utf-8'),Loader=getattr(yaml,"CSafeLoader",yaml.SafeLoader)) for p in [*(A/'openapi').glob('*.yaml'), PUBLIC_SPEC]}
 cases=read(A/'contracts/common-dto-cases.json')['cases']; n=0
 for name,d in specs.items():
  for c in cases:
   s=d['components']['schemas'].get(c['schema'])
   if s is None:continue
   expected=c['public_valid'] if name=='public-api.yaml' else c['internal_valid']
   assert valid(d,s,c['body'])==expected,(name,c['id']);n+=1
 policy=read(A/'llm-provider-policy.example.json'); examples=read(A/'contracts/llm-provider-examples.json'); ep=policy['example_only']; roots={x['base_url']:x for x in ep['external_api_roots']+[ep['local_api_root']]}
 assert policy['api_format']=='openai_chat_completions_compatible'
 assert not policy['external_api_roots'] and policy['local_api_root'] is None
 pub=specs.get('public-api.yaml')
 for m in examples['model_create']:
  if pub:assert valid(pub,pub['components']['schemas']['ModelCreate'],m)
  r=roots[m['base_url']]; profile=next(x for x in r['allowed_model_profiles'] if x['provider_model_id']==m['provider_model_id'])
  assert profile['tokenizer_profile']==m['tokenizer_profile'] and m['tokenizer_profile'] in ep['tokenizer_profiles']
  gp=m['generation_parameters'];assert gp.get('output_limit_field','max_tokens')==profile['output_limit_field']
  assert set(gp)-{'output_limit_field'}<=set(profile['optional_parameters'])
  assert r['probe_path'].startswith('/')
  if m['deployment_type']=='external':assert m['api_key'] and r['probe_path']==__import__('urllib.parse',fromlist=['urlsplit']).urlsplit(m['base_url']).path+'/models'
 for m,req in zip(examples['model_create'],examples['requests']):
  assert req['url']==m['base_url'].rstrip('/')+'/chat/completions'
  b=req['body']; assert b['model']==m['provider_model_id'] and b['stream'] is False
  field=m['generation_parameters'].get('output_limit_field','max_tokens'); assert b[field]==m['max_output_tokens'] and len({'max_tokens','max_completion_tokens'}&b.keys())==1
  assert all(x['role'] in ['system','user','assistant'] and isinstance(x['content'],str) for x in b['messages'])
 print(f'PASS: {n} common DTO checks; {len(examples["model_create"])} synthetic policy/model profiles; {len(examples["requests"])} request examples. No runtime tests.')
if __name__=='__main__':main()
