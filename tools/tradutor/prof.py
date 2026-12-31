# 2. O professor (modelo grande) traduz falas curtas; das 4 respostas fica a mais brasileira e mais perto da legenda humana.
import ctranslate2,sentencepiece as spm,random,re,sys,time
from falas import PT,KEEP
sp=spm.SentencePieceProcessor('vocab.spm'); t=ctranslate2.Translator('professor-ct2','cpu',compute_type='int8',intra_threads=3)
R=random.Random(5); L=[]; seen=set()
HOT=re.compile(r"\b(damn|hell|bastard|idiot|fool|kill|die|dead|sword|power|monster|master|lord|lady|duke|king|queen|prince|princess|knight|guild|dungeon|magic|mana|skill|level|quest|hunter|demon|dragon|enemy|fight|blood|revenge|brat|shut up|what the|how dare|let go|get out|stop|wait|run|hey|huh|ugh|tch|damn it|come on|kidding|no way|i'll|don't|can't|you're)\b",re.I)
for l in open('leg.tsv'):
    f,e,p=l.rstrip('\n').split('\t'); n=len(e.split())
    if n<2 or n>22: continue
    c=.018+.05*(n<=9)*bool(HOT.search(e))+.02*(n<=9)
    if R.random()<c:
        e=re.sub(r'^\s*-\s*','',e).strip(); k=e.lower()
        if k in seen or not e[:1].isalpha() or ' -' in e: continue
        seen.add(k); L.append((e,re.sub(r'^\s*-\s*','',p)))
R.shuffle(L); print(len(L),flush=True)
def grams(s): s=' '+s.lower()+' '; return set(s[i:i+3] for i in range(len(s)-2))
def near(a,b): a,b=grams(a),grams(b); return 2*len(a&b)/max(1,len(a)+len(b))
def eu(s): return sum(1 for x in PT.finditer(s) if x.group(0).lower() not in KEEP)
fo=open('prof.tsv','a'); B=3000; b=time.time()
for i in range(int(sys.argv[1]),len(L),B):
    c=L[i:i+B]; q=t.translate_batch([sp.encode(e,out_type=str)+['</s>'] for e,_ in c],max_batch_size=2048,batch_type='tokens',beam_size=4,num_hypotheses=4,return_scores=True)
    for (e,p),r in zip(c,q):
        o=[sp.decode(h) for h in r.hypotheses]; v=[-.45*j+1.6*near(x,p)-1.2*eu(x)+.25*bool(re.search(r'\bvocês?\b',x,re.I)) for j,x in enumerate(o)]; j=max(range(4),key=v.__getitem__)
        fo.write(f"{eu(o[j])}\t{near(o[j],p):.2f}\t{e}\t{o[j]}\t{o[0]}\t{p}\n")
    fo.flush(); print(i+B,int(time.time()-b),flush=True)
