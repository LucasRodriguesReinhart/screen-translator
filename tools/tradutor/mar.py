# 2. De que lado do Atlantico e a frase: palavras e pares de palavras, com as marcas que deram o rotulo escondidas.
import re,random,torch,sys,numpy as np
from falas import PT,BR,KEEP
from dados import MORE
N=1<<20; torch.set_num_threads(2); R=random.Random(2)
def toks(t): return re.findall(r"[\w]+(?:-[\w]+)*|[?!.,]",t.lower())
def h(s): 
    x=2166136261
    for c in s.encode(): x=((x^c)*16777619)&0xffffffff
    return x%N
def feats(w): w=['<']+w+['>']; return [h(a) for a in w[1:-1]]+[h(a+' '+b) for a,b in zip(w,w[1:])]+[h(a+' _ '+c) for a,c in zip(w,w[2:])]
class M(torch.nn.Module):
    def __init__(s): super().__init__(); s.e=torch.nn.EmbeddingBag(N,1,mode='mean',sparse=True); s.b=torch.nn.Parameter(torch.zeros(1)); torch.nn.init.zeros_(s.e.weight)
    def forward(s,X): o=torch.tensor([0]+[len(x) for x in X[:-1]]).cumsum(0); return s.e(torch.tensor([i for x in X for i in x]),o)[:,0]*4+s.b
def load(): m=M(); m.load_state_dict(torch.load('mar.pt')); return m
@torch.no_grad()
def score(m,L,B=4096):
    o=[]
    for i in range(0,len(L),B): o+=m([feats(toks(x)) or [0] for x in L[i:i+B]]).tolist()
    return o
if __name__=='__main__':
    X=[];Y=[];c=[0,0]
    for l in open('pt.txt'):
        if len(l)>140 or len(l)<12: continue
        a=[m for m in PT.finditer(l) if m[0].lower() not in KEEP]+list(MORE.finditer(l)); b=list(BR.finditer(l))
        if bool(a)==bool(b): continue
        y=int(bool(b))
        if c[y]>=420000: continue
        c[y]+=1; t=l
        for m in sorted(a+b,key=lambda m:-m.start()): t=t[:m.start()]+' * '+t[m.end():]
        w=[x for x in re.findall(r"[\w]+(?:-[\w]+)*|[?!.,*]",t.lower())]
        X.append([i for i in feats(w)]); Y.append(y)
    print(c,flush=True); I=list(range(len(X))); R.shuffle(I); T=I[:8000]; I=I[8000:]; m=M(); o=torch.optim.SparseAdam([m.e.weight],lr=.02); q=torch.optim.Adam([m.b],lr=.01)
    for ep in range(3):
        R.shuffle(I)
        for i in range(0,len(I),512):
            b=I[i:i+512]; L=torch.nn.functional.binary_cross_entropy_with_logits(m([X[j] or [0] for j in b]),torch.tensor([float(Y[j]) for j in b])); o.zero_grad(); q.zero_grad(); L.backward(); o.step(); q.step()
        with torch.no_grad(): p=m([X[j] or [0] for j in T])>0; print(ep,float((p==torch.tensor([bool(Y[j]) for j in T])).float().mean()),flush=True)
    torch.save(m.state_dict(),'mar.pt')
    for s,x in zip(score(m,E:=["Só temos uma hipótese!","Isso só nos vai dar dois!","Deixa o Keller para o fim.","Vou ganhar dinheiro.","O que te importa se me aconteceu?","Tenho que ir embora agora.","Me dá isso.","A sério?","Sério?","Que diabos é isso?","Mas que raio é isso?","Eu quero ir com você","Tenho de ir.","Queria dizer-te uma coisa","A gente se vê","Isto é a minha casa.","O que se passa?","O que está acontecendo?","Está bem.","Tudo bem."]),E): print('%.2f'%s,x)
