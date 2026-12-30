# 6. python treino.py aluno.npz HORAS SEMENTE SAIDA.npz [PASSO]. Ensina o tradutor pequeno: falas do Brasil, falas do modelo grande, textos gerais e as falas escritas a mao.
import torch,random,sys,time,re
from modelo import Aluno,sp,calm
torch.set_num_threads(4); R=random.Random(int(sys.argv[3]) if len(sys.argv)>3 else 1); torch.manual_seed(1)
START,HOURS=sys.argv[1],float(sys.argv[2]); OUT=sys.argv[4]
MIX={'mao':.11,'molde':.05,'gente':.34,'prof':.24,'geral':.26}; LR=float(sys.argv[5]) if len(sys.argv)>5 else 1.5e-4
D={k:[] for k in MIX}
for l in open('treino2.tsv'):
    k,e,p=l.rstrip('\n').split('\t'); D[k].append((e,p))
if MIX['gente']:
    for l in open('gente2.tsv'): e,p=l.rstrip('\n').split('\t'); D['gente'].append((e,p))
for v in D.values(): R.shuffle(v)
at={k:0 for k in D}; print({k:len(v) for k,v in D.items()},flush=True)
def one(k):
    v=D[k]; at[k]+=1; return v[at[k]%len(v)]
def noise(k,e,p):
    if k!='geral' and R.random()<.06 and len(e.split())<9:
        a,b=one(k); e,p=e+' '+a,p+' '+b
    r=R.random()
    if k!='geral' and r<.33 or r<.04: e=calm(e.upper())
    if R.random()<.03: e=re.sub(r"(\w)'(\w)",r'\1\2',e)
    if R.random()<.04 and ' ' in e:
        i=R.choice([m.start() for m in re.finditer(' ',e)]); e=e[:i]+e[i+1:]
    if R.random()<.03: e=re.sub(r'(?<=\w)l(?=\w)','I',e,count=1) if R.random()<.5 else re.sub(r'\bI\b','l',e,count=1)
    if R.random()<.05 and e[-1:] in '.!' and p[-1:] in '.!' and e[-2:-1].isalnum(): e,p=e[:-1],p[:-1]
    if R.random()<.02 and e[-1:]=='.' and p[-1:]=='.': e,p=e+'..',p+'..'
    return e,p
ks,ws=list(MIX),list(MIX.values())
def pool(n=6000,most=1400):
    P=[]
    for k in R.choices(ks,ws,k=n):
        e,p=noise(k,*one(k)); a,b=sp.encode(e)[:120]+[0],sp.encode(p)[:140]+[0]; P.append((a,b,k))
    P.sort(key=lambda x:(max(len(x[0]),len(x[1])),R.random())); B=[];c=[];m=0
    for x in P:
        w=max(m,len(x[0]),len(x[1]))
        if c and w*(len(c)+1)>most: B.append(c); c=[]; w=max(len(x[0]),len(x[1]))
        c.append(x); m=w
    B.append(c); R.shuffle(B); return B
m=Aluno(START).train(); m.drop=.05
P=list(m.parameters()); opt=torch.optim.Adam(P,lr=LR,betas=(.9,.98),eps=1e-9); ema=[p.detach().clone() for p in P]; USUAL=torch.arange(8000)
t0=time.time(); step=0; tok=0; acc=[]; last=t0
def pad(L): n=-(-max(map(len,L))//4)*4; return torch.tensor([x+[0]*(n-len(x)) for x in L]),torch.tensor([[True]*len(x)+[False]*(n-len(x)) for x in L])
def snap(name):
    now=[p.detach().clone() for p in P]
    with torch.no_grad(): [p.copy_(e) for p,e in zip(P,ema)]
    m.save(name,Y)
    with torch.no_grad(): [p.copy_(e) for p,e in zip(P,now)]
import numpy as np; Y=np.load(START)['special:model.yml']
saved=t0
while time.time()-t0<HOURS*3600:
    for c in pool():
        f=(time.time()-t0)/(HOURS*3600)
        if f>=1: break
        for g in opt.param_groups: g['lr']=LR*min(1,(step+1)/300)*(1-.9*f)
        S,k=pad([x[0] for x in c]); T,g=pad([x[1] for x in c]); inp=torch.cat([torch.zeros(len(c),1,dtype=torch.long),T[:,:-1]],1)
        ids=torch.unique(torch.cat([USUAL,T[g],S[k],torch.randint(8000,32000,(400,))])); 
        with torch.autocast('cpu',torch.bfloat16):
            ctx,q=m.encode(S,k); x,_=m.hidden(inp,ctx,q); x=x[g]; W=m.p['Wemb'][ids]; lo=x@W.t()
        lo=lo.float()+m.p['decoder_ff_logit_out_b'].view(-1)[ids]; y=torch.searchsorted(ids,T[g])
        L=torch.nn.functional.cross_entropy(lo,y,label_smoothing=.05); opt.zero_grad(set_to_none=True); L.backward(); torch.nn.utils.clip_grad_norm_(P,1.); opt.step(); step+=1; tok+=int(g.sum()); acc.append(float(L.detach()))
        d=min(.9995,(step+1)/(step+10))
        torch._foreach_lerp_(ema,[p.detach() for p in P],1-d)
        if step%100==0: print(step,'%.3f'%(sum(acc)/len(acc)),'%.0f tok/s'%(tok/(time.time()-t0)),int(time.time()-t0),flush=True); acc=[]
        if time.time()-saved>420: snap(OUT); saved=time.time()
snap(OUT); print('fim',step,flush=True)
