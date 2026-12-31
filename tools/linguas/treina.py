# Identificador de lingua pequeno: soma de pesos de pedacos de palavra (1 a 4 letras) e palavras inteiras, para textos de 1 a 10 palavras.
# Entradas, na pasta atual: <lingua>.txt, uma frase por linha (as frases soltas das legendas e paginas usadas nos modelos da Mozilla), e
# wf/wordfreq, os dados do pacote wordfreq do PyPI (CC BY-SA 4.0). Saida: lid.npz, que vira dados/linguas.bin.
import re,random,gzip,torch,sys,math,numpy as np
import msgpack
LANGS='en pt es fr de it nl pl tr vi id'.split(); N=1<<15
R=random.Random(3)
def clean(t): return t.replace(' ','').replace('▁',' ')
def norm(t):
    t=t.lower().replace('’',"'"); return [w.strip("'") for w in re.split(r"[^\w']+|[\d_]+",t) if w.strip("'")]
def h(s):
    x=2166136261
    for c in s: x=((x^ord(c))*16777619)&0xffffffff
    return (x^(x>>15))&(N-1)
CACHE={}
def feats(w):
    f=CACHE.get(w)
    if f is None:
        b='<'+w+'>'; f=[h(b)]+[h(b[i:i+n]) for n in (2,3,4) for i in range(len(b)-n+1) if n<len(b)]
        if len(w)==1: f=[h(b)]
        if len(CACHE)<3000000: CACHE[w]=f
    return f
def words_freq(l):
    try: d=msgpack.unpackb(gzip.open(f'wf/wordfreq/data/large_{l}.msgpack.gz').read(),raw=False)
    except FileNotFoundError: d=msgpack.unpackb(gzip.open(f'wf/wordfreq/data/small_{l}.msgpack.gz').read(),raw=False)
    W=[];P=[]
    for i,b in enumerate(d[1:]):
        for w in b:
            if re.fullmatch(r"[^\W\d_]+('[^\W\d_]+)?",w): W.append(w); P.append(10**(-i/100))
    import itertools; return W,list(itertools.accumulate(P))
def data(per):
    X=[]
    for k,l in enumerate(LANGS):
        T=[]
        if l in ('tr','id'):
            W,P=words_freq(l); 
            for _ in range(per): T.append(R.choices(W,cum_weights=P,k=R.choice([1,2,2,3,3,4,5,6,8])))
        else:
            L=[clean(x) for x in open(f'{l}.txt')]; R.shuffle(L)
            W,P=words_freq(l)
            for x in L:
                w=norm(x)
                if not w: continue
                n=R.choice([1,2,2,3,3,4,5,6,8,10]); i=R.randrange(max(1,len(w)-n+1)); T.append(w[i:i+n])
                if len(T)>=per*.8: break
            while len(T)<per: T.append(R.choices(W,cum_weights=P,k=R.choice([1,2,3,4])))
        for w in T:
            if R.random()<.06 and any(len(x)>3 for x in w):   # erro de leitura
                j=R.randrange(len(w)); w=list(w); w[j]=re.sub('i','l',w[j],count=1) if 'i' in w[j] else w[j].replace('o','0',1)
            if l in ('pt','es','fr','de','pl','it') and R.random()<.05:
                import unicodedata; w=[''.join(c for c in unicodedata.normalize('NFD',x) if not unicodedata.combining(c)) for x in w]
            X.append(([f for x in w for f in feats(x)],k))
    R.shuffle(X); return X
if __name__=='__main__':
    torch.set_num_threads(3); X=data(330000); print(len(X),flush=True); V=X[-40000:]; X=X[:-40000]
    E=torch.nn.EmbeddingBag(N,len(LANGS),mode='sum'); torch.nn.init.zeros_(E.weight); B=torch.nn.Parameter(torch.zeros(len(LANGS)))
    o=torch.optim.Adam([{'params':E.parameters(),'lr':.02},{'params':[B],'lr':.01}]); bs=4096
    def bat(c):
        f=[i for a,_ in c for i in a]; off=[0]
        for a,_ in c[:-1]: off.append(off[-1]+len(a))
        n=torch.tensor([max(1,len(a)) for a,_ in c]).float()[:,None]
        return torch.tensor(f),torch.tensor(off),n,torch.tensor([k for _,k in c])
    out=lambda f,off,n:E(f,off)/n.sqrt()+B
    S=len(X)//bs*3; q=0
    for ep in range(3):
        R.shuffle(X)
        for i in range(0,len(X)-bs+1,bs):
            for g in o.param_groups: g['lr']=.03*(1-q/S)+.0005
            q+=1; f,off,n,y=bat(X[i:i+bs]); l=torch.nn.functional.cross_entropy(out(f,off,n),y)+2e-7*E.weight.pow(2).sum(); o.zero_grad(); l.backward(); o.step()
        with torch.no_grad(): f,off,n,y=bat(V); print(ep,float(l),float((out(f,off,n).argmax(1)==y).float().mean()),float(E.weight.abs().max()),flush=True)
    W=E.weight.detach().numpy(); np.savez('lid.npz',W=W,B=B.detach().numpy())
