from pathlib import Path
import re
root=Path('backend/src'); api=root/'Orcai.Api'; infra=root/'Orcai.Infrastructure'
script=Path('artifacts/refactor-services.py').read_text(encoding='utf-8-sig')
ns={'re':re}; exec(script[script.index('def transform('):script.index('\ndef extract(')],ns); transform=ns['transform']
for file,cls in [('CatalogEndpoints','CatalogService'),('QuoteEndpoints','QuoteService'),('PublicQuoteEndpoints','PublicQuoteService'),('ChargeEndpoints','ChargeService'),('DashboardEndpoints','DashboardService'),('AccountEndpoints','AccountService'),('QuotePdf','QuoteDocumentService')]:
    f=api/(file+'.cs'); s=f.read_text(encoding='utf-8'); sf=infra/'Services'/(cls+'.cs'); service=sf.read_text(encoding='utf-8')
    pattern=r'(\w+\.Map(?:Get|Post|Put|Delete)\([^\n]*?service\.(\w+)\([^\n]*?ToHttpResult\(notifications\)(?:; \}\);|\);))'
    matches=list(re.finditer(pattern,s))
    for m in reversed(matches):
        name=m[2]; sm=re.search(r'    public Task<ServiceResult> '+name+r'\(.*?(?=\n    (?:public|private)|\n\}$)',service,re.S); assert sm,(file,name)
        method=sm[0]
        if method.rstrip().endswith('});'): continue
        ending=re.search(r'^\s*\}\)([^\n]*);',s[m.end():],re.M); assert ending,(file,name)
        remainder=s[m.end():m.end()+ending.start()]
        method=method.rstrip()+'\n'+transform(remainder)+'\n        });\n'
        method=transform(method)
        service=service[:sm.start()]+method+service[sm.end():]
        suffix=ending[1] # ; or .Require...
        route=m[1][:-1]+suffix+';'
        s=s[:m.start()]+route+s[m.end()+ending.end():]
    service=service.replace('return Decide(', 'return await Decide(').replace('DummyPassword.Hash','DummyHash')
    validators={'Customer':'CustomerRequest','Product':'ProductRequest','Quote':'QuoteRequest','Register':'RegisterRequest','Login':'LoginRequest','Business':'UpdateBusinessRequest'}
    extra=''.join(f', IValidator<{t}> {v.lower()}Validator' for v,t in validators.items() if f'{v.lower()}Validator' in service and f'IValidator<{t}>' not in service)
    service=service.replace(') : ServiceBase(notifications)',extra+') : ServiceBase(notifications)',1)
    f.write_text(s,encoding='utf-8'); sf.write_text(service,encoding='utf-8')
# Undo Windows default-decoding artifacts introduced when reading UTF-8 originals.
for f in root.rglob('*.cs'):
    if 'obj' in f.parts or 'bin' in f.parts: continue
    s=f.read_text(encoding='utf-8-sig')
    # Only strings containing mojibake can be reversed (new correctly encoded strings untouched).
    def repair(m):
        text=m[0]
        if '\u00c3' in text or '\u00c2' in text:
            try: return text.encode('cp1252').decode('utf-8')
            except (UnicodeEncodeError,UnicodeDecodeError): pass
        return text
    s=re.sub(r'"[^"\n]*"',repair,s)
    f.write_text(s,encoding='utf-8')
