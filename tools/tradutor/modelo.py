# O mesmo modelo pequeno que os aplicativos usam (Marian: 6 camadas de leitura, 4 de escrita com SSRU), em PyTorch, para poder ensinar.
# Sozinho, traduz: python modelo.py MODELO.npz textos.txt
import math,re,struct,sys
import numpy as np,torch,torch.nn as nn,torch.nn.functional as F,sentencepiece as spm
D,H,L=384,8,16
def ln(x,s,b): return F.layer_norm(x,(D,),None,None,1e-6)*s+b
class Aluno(nn.Module):
    def __init__(s,path):
        super().__init__(); z=np.load(path); s.names=[k for k in z.files if k!='special:model.yml']
        s.p=nn.ParameterDict({k:nn.Parameter(torch.from_numpy(z[k].copy())) for k in s.names}); s.drop=0.; s.stats=None
        pos=torch.arange(512).float()[:,None]; f=torch.exp(-math.log(10000)*torch.arange(D//2).float()/(D//2-1))
        s.register_buffer('pe',torch.cat([torch.sin(pos*f),torch.cos(pos*f)],1))
    def lin(s,x,W,b=None):
        if s.stats is not None: s.stats.setdefault(W,[]).append(float(x.detach().abs().max()))
        y=x@s.p[W]; return y if b is None else y+s.p[b]
    def d(s,x): return F.dropout(x,s.drop,s.training) if s.drop else x
    def att(s,n,q,kv,mask):
        B,T,_=q.shape; S=kv.shape[1]; g=lambda x,t: x.view(B,t,H,D//H).transpose(1,2)
        a=F.scaled_dot_product_attention(g(s.lin(q,n+'_Wq',n+'_bq'),T),g(s.lin(kv,n+'_Wk',n+'_bk'),S),g(s.lin(kv,n+'_Wv',n+'_bv'),S),attn_mask=mask)
        o=s.lin(a.transpose(1,2).reshape(B,T,D),n+'_Wo',n+'_bo'); return ln(q+s.d(o),s.p[n+'_Wo_ln_scale'],s.p[n+'_Wo_ln_bias'])
    def ff(s,n,x):
        o=s.lin(torch.relu(s.lin(x,n+'_W1',n+'_b1')),n+'_W2',n+'_b2'); return ln(x+s.d(o),s.p[n+'_ffn_ln_scale'],s.p[n+'_ffn_ln_bias'])
    def emb(s,i): return F.embedding(i,s.p['Wemb'])*math.sqrt(D)
    def encode(s,src,mask):
        x=s.d(s.emb(src)+s.pe[:src.shape[1]]); m=mask[:,None,None,:]
        for l in range(1,7): x=s.ff(f'encoder_l{l}_ffn',s.att(f'encoder_l{l}_self',x,x,m))
        return x,m
    def rnn(s,n,x,c=None):
        f=torch.sigmoid(s.lin(x,n+'_Wf',n+'_bf')); v=(1-f)*s.lin(x,n+'_W'); c=torch.zeros_like(x[:,0]) if c is None else c; o=[]
        for a,b in zip(f.unbind(1),v.unbind(1)): c=a*c+b; o.append(c)
        return ln(x+s.d(torch.relu(torch.stack(o,1))),s.p[n+'_ffn_ln_scale'],s.p[n+'_ffn_ln_bias']),c
    def hidden(s,tgt_in,ctx,m,state=None,at=0):
        e=s.emb(tgt_in); 
        if at==0: e=torch.cat([torch.zeros_like(e[:,:1]),e[:,1:]],1)
        x=s.d(e+s.pe[at:at+tgt_in.shape[1]]); st=[]
        for l in range(1,5):
            x,c=s.rnn(f'decoder_l{l}_rnn',x,None if state is None else state[l-1]); st.append(c); x=s.ff(f'decoder_l{l}_ffn',s.att(f'decoder_l{l}_context',x,ctx,m))
        return x,st
    def logits(s,x): 
        if s.stats is not None: s.stats.setdefault('out',[]).append(float(x.detach().abs().max()))
        return x@s.p['Wemb'].t()+s.p['decoder_ff_logit_out_b']
    @torch.no_grad()
    def greedy(s,src,mask,most=80):
        ctx,m=s.encode(src,mask); B=len(src); y=torch.zeros(B,1,dtype=torch.long); st=None; out=[]; done=torch.zeros(B,dtype=torch.bool)
        for t in range(most):
            x,st=s.hidden(y,ctx,m,st,t); l=s.logits(x[:,0]); l[:,1]=-1e9; y=l.argmax(-1,keepdim=True); y[done]=0; out.append(y); done|=y[:,0]==0
            if done.all(): break
        return torch.cat(out,1)
    def save(s,path,yml):
        np.savez(path,**{k:v.detach().numpy() for k,v in s.p.items()},**{'special:model.yml':yml})
# O arquivo .bin do Marian: os bytes, e de cada matriz o tipo, a forma, o tamanho e onde ela comeca.
def ler_bin(p):
    b=open(p,'rb').read(); _,n=struct.unpack_from('<QQ',b,0); o=16; H=[struct.unpack_from('<4Q',b,16+32*i) for i in range(n)]; o+=32*n; names=[];shapes=[];T={}
    for h in H: names.append(b[o:o+h[0]-1].decode()); o+=h[0]
    for h in H: shapes.append(struct.unpack_from('<%dI'%h[2],b,o)); o+=4*h[2]
    o+=8+struct.unpack_from('<Q',b,o)[0]
    for h,k,s in zip(H,names,shapes): T[k]=(h[1],s,h[3],o); o+=h[3]
    return b,T
sp=spm.SentencePieceProcessor('vocab.spm'); torch.set_num_threads(4)
# Texto todo em maiusculas chega ao modelo em minusculas, como nos aplicativos.
def calm(t):
    if t.upper()!=t: return t
    t=t.lower(); t=re.sub(r"\bi\b",'I',t); return re.sub(r'(^|[.!?]\s+)(\W*)(\w)',lambda m:m[1]+m[2]+m[3].upper(),t)
def batch(ids,eos=0):
    n=max(map(len,ids)); return torch.tensor([i+[0]*(n-len(i)) for i in ids]),torch.tensor([[True]*len(i)+[False]*(n-len(i)) for i in ids])
def go(m,lines,cap=True):
    m.eval(); ids=[sp.encode(calm(l) if cap else l)+[0] for l in lines]; s,k=batch(ids); o=m.greedy(s,k); return [sp.decode([i for i in r if i>1]) for r in o.tolist()]
if __name__=='__main__':
    m=Aluno(sys.argv[1]); L=[l.strip() for f in sys.argv[2:] for l in open(f) if l.strip()]; [print(a,'|',b) for a,b in zip(L,go(m,L))]
