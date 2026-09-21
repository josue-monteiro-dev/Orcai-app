from pathlib import Path
import re
script=Path('artifacts/refactor-services.py').read_text(encoding='utf-8-sig'); ns={'re':re}; exec(script[script.index('def transform('):script.index('\ndef extract(')],ns); transform=ns['transform']
a=Path('backend/src/Orcai.Api/ChargeEndpoints.cs'); f=Path('backend/src/Orcai.Infrastructure/Services/ChargeService.cs'); s=a.read_text(encoding='utf-8'); t=f.read_text(encoding='utf-8')
for name in ['MarkPaid','Create']:
 m=re.search(r'\w+\.MapPost\([^\n]*service\.'+name+r'[^\n]*;',s)
 end=re.search(r'^\s*\}\);',s[m.end():],re.M)
 remainder=s[m.end():m.end()+end.start()]
 sm=re.search(r'    public Task<ServiceResult> '+name+r'\(.*?(?=\n    (?:public|private))',t,re.S)
 t=t[:sm.start()]+transform(sm[0]+remainder)+'\n        });\n'+t[sm.end():]
 s=s[:m.end()]+s[m.end()+end.end():]
f.write_text(t,encoding='utf-8'); a.write_text(s,encoding='utf-8')
f=Path('backend/src/Orcai.Infrastructure/Services/DashboardService.cs'); s=f.read_text(encoding='utf-8'); s=s.replace('\n        });\n\n}', '\n            });\n        });\n\n}'); f.write_text(s,encoding='utf-8')
f=Path('backend/src/Orcai.Api/DashboardEndpoints.cs'); s=f.read_text(encoding='utf-8').replace('.ToHttpResult(notifications));\n        }).RequireAuthorization();','.ToHttpResult(notifications)).RequireAuthorization();'); f.write_text(s,encoding='utf-8')
