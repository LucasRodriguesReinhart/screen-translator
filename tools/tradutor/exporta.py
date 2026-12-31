# 8. Passa o modelo ensinado (pesos inteiros em .npz) para o formato leve que os dois apps abrem: pesos de 8 bits do Marian.
#   python exporta.py ENSINADO.npz MOLDE.bin SAIDA.bin FRASES.tsv
# MOLDE e o modelo da Mozilla de onde se partiu: dele vem a ordem das partes e a configuracao. FRASES sao textos comuns, "ingles<TAB>portugues",
# para medir o tamanho do que passa em cada conta (o "QuantMultA" do arquivo).
import struct,sys,numpy as np,torch
from modelo import Aluno,ler_bin,sp,calm,batch

def escala(w):
    # Cortar um pouco as pontas deixa o resto dos pesos mais exato: fica a escala de menor erro.
    top=np.abs(w).max(); best=None
    for part in np.linspace(.6,1,21):
        s=127/(top*part); e=float(((np.clip(np.rint(w*s),-127,127)/s-w)**2).sum())
        if best is None or e<best[0]: best=(e,s)
    return np.float32(best[1])

def medidas(m,frases):
    m.eval(); m.stats={}
    with torch.no_grad():
        for e,p in frases:
            s,k=batch([sp.encode(calm(e))[:120]+[0]]); c,q=m.encode(s,k)
            x,_=m.hidden(torch.tensor([[0]+sp.encode(p)[:120]]),c,q); m.logits(x)
    st,m.stats=m.stats,None
    return {k:127/(np.mean(v)+1.1*np.std(v)) for k,v in st.items()}

def exporta(npz,molde,saida,frases):
    m=Aluno(npz); P={k:v.detach().numpy() for k,v in m.p.items()}; A=medidas(m,frases)
    b,T=ler_bin(molde); out=bytearray(b)
    for k,(tipo,forma,n,at) in T.items():
        if k=='special:model.yml': continue
        if k.endswith('_QuantMultA'):
            w=k[:-11]; struct.pack_into('<f',out,at,A['out' if w in ('none','Wemb') else w]); continue
        w=P[k]
        if tipo==0x4101:
            s=escala(w); q=np.clip(np.rint((w if 'Wemb' in k else w.T)*s),-127,127).astype('i1').tobytes()
            out[at:at+len(q)]=q; struct.pack_into('<f',out,at+len(q),s)
        else: d=w.astype('<f4').tobytes(); out[at:at+len(d)]=d
    open(saida,'wb').write(out)

if __name__=='__main__': torch.set_num_threads(1); exporta(sys.argv[1],sys.argv[2],sys.argv[3],[l.rstrip('\n').split('\t')[-2:] for l in open(sys.argv[4],encoding='utf-8') if '\t' in l])
