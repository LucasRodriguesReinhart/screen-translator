# 4. Legendas de gente do Brasil, so as que o proprio modelo acha uma traducao possivel.
import torch,random,sys,time,re
from modelo import Aluno,sp,batch
from dados import eu,fix,tidy
from mar import load,score
R=random.Random(4); torch.set_num_threads(4); m=Aluno('aluno.npz').eval(); C=[]; seen=set(); W=re.compile(r"\w")
for l in open('leg.tsv'):
    if l[0]!='1': continue
    _,e,p=l.rstrip('\n').split('\t'); e=re.sub(r'^\s*-\s*','',e); p=fix(re.sub(r'^\s*-\s*','',p)); n=len(e.split())
    if not 1<=n<=20 or not e[:1].isalnum() or not e[0]==e[0].upper() or ' - ' in e or e.lower() in seen or eu(p): continue
    if re.search(r"polícia\b|\b(é|foi|são) polícia",p) and 'polic' not in e.lower() and 'cop' not in e.lower(): continue
    seen.add(e.lower()); C.append((tidy(e),tidy(p)))
R.shuffle(C); print(len(C),flush=True); b=load(); s=score(b,[p for _,p in C]); C=[(e,p,x) for (e,p),x in zip(C,s) if x>-.2]; print('mar',len(C),flush=True); C=C[:int(sys.argv[1])]
C=sorted(C,key=lambda c:len(c[0])+len(c[1])); t=time.time(); fo=open('gente.tsv','w'); B=256
with torch.no_grad(), torch.autocast("cpu",torch.bfloat16):
    for i in range(0,len(C),B):
        c=C[i:i+B]; S,k=batch([sp.encode(e)+[0] for e,_,_ in c]); T,g=batch([sp.encode(p)+[0] for _,p,_ in c]); ctx,q=m.encode(S,k)
        inp=torch.cat([torch.zeros(len(c),1,dtype=torch.long),T[:,:-1]],1); x,_=m.hidden(inp,ctx,q); lp=torch.log_softmax(m.logits(x).float(),-1).gather(-1,T[...,None])[...,0]*g
        lp=lp.float(); v=lp.sum(1)/g.sum(1)
        for (e,p,a),z in zip(c,v.tolist()): fo.write(f'{z:.2f}\t{a:.2f}\t{e}\t{p}\n')
        if i%(B*40)==0: print(i,int(time.time()-t),flush=True)
