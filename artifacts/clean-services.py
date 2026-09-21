from pathlib import Path
import re
root=Path('backend/src')
for f in root.rglob('*.cs'):
 if 'obj' in f.parts or 'bin' in f.parts: continue
 s=f.read_text(encoding='utf-8')
 def repair(m):
  t=m[0]
  while '\u00c3' in t or '\u00c2' in t:
   try: fixed=t.encode('cp1252').decode('utf-8')
   except (UnicodeEncodeError,UnicodeDecodeError): break
   if t==fixed: break
   t=fixed
  return t
 s=re.sub(r'"[^"\n]*"',repair,s)
 if f.stem in ['AccountService','ChargeService','DashboardService','QuoteDocumentService']: s=s.replace(', ICurrentTenant tenant','')
 if f.parent.name=='Services':
  for use,token in [('using FluentValidation;\n','IValidator<'),('using Microsoft.AspNetCore.Identity;\n','PasswordHasher'),('using Npgsql;\n','Postgres'),('using System.Text.RegularExpressions;\n','Regex.')]:
   if token not in s: s=s.replace(use,'')
  s=s.replace('\n\n        });','\n        });')
 if f.name=='QuotePdf.cs': s=s.replace('using Microsoft.EntityFrameworkCore;\n','').replace('using Orcai.Infrastructure;\n','')
 f.write_text(s,encoding='utf-8')
f=root/'Orcai.Infrastructure/Services/QuoteService.cs'; s=f.read_text(encoding='utf-8'); start=s.index('        if (!await db.Customers.AnyAsync',s.index('private async Task<ServiceResult?> CheckReferences')); end=s.index('\n    }',start)
s=s[:start]+'''        if (!await db.Customers.AnyAsync(x => x.Id == r.CustomerId, ct))
            notifications.Add(nameof(r.CustomerId), "Selecione um cliente da sua empresa.");
        var ids = r.Items.Where(x => x.ProductServiceId != null).Select(x => x.ProductServiceId!.Value).Distinct().ToArray();
        if (await db.Products.CountAsync(x => ids.Contains(x.Id) && x.Active, ct) != ids.Length)
            notifications.Add(nameof(r.Items), "Produto/serviço inválido ou inativo.");
        return notifications.HasNotifications ? Invalid() : null;'''+s[end:]; f.write_text(s,encoding='utf-8')
f=root/'Orcai.Infrastructure/Services/ServiceBase.cs'; s=f.read_text(encoding='utf-8').replace('        try { return await action(); }','        if (notifications.HasNotifications) return Invalid();\n        try { return await action(); }'); f.write_text(s,encoding='utf-8')
f=root/'Orcai.Infrastructure/Services/ChargeService.cs'; s=f.read_text(encoding='utf-8').replace('Reject("Informe um vencimento entre hoje e os próximos cinco anos.")','Reject("Informe um vencimento entre hoje e os próximos cinco anos.", key: nameof(r.DueDate))').replace('Reject("Forma de pagamento inválida.")','Reject("Forma de pagamento inválida.", key: nameof(r.PaymentMethod))'); f.write_text(s,encoding='utf-8')
