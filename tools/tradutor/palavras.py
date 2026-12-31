# python palavras.py DICIONARIO.txt FRASES... > dados/palavras.txt. A lista com que os dois aplicativos corrigem a palavra que o leitor de texto leu
# com uma letra trocada ("kinq" -> "king", "tomorro" -> "tomorrow") e separam as que ele grudou ("ofcourse" -> "of course"). FRASES sao textos em ingles, uma frase por linha; em "falas:ARQUIVO.tsv" a
# frase e a segunda coluna. DICIONARIO tem uma palavra por linha.
#
# Cada linha da lista e uma palavra. Com uma letra maiuscula no fim, e palavra comum, e a letra diz quanto (duas a cada vez que dobra). Sem ela, e
# palavra rara, nome ou giria que a regra trocaria por engano, e por isso fica como esta. A conta e a mesma de English.kt e English.cs.
import collections,math,multiprocessing,re,sys
WORD=re.compile(r"[A-Za-z]+(?:'[a-z]+)?")
COMMON=800   # vezes que a palavra tem de aparecer para servir de correcao
RATIO=6      # a escolhida tem de ser 8 vezes mais comum que a segunda (tres dobras)
ALIKE='nrmu nh bh iljt ltf rt ceo aeo as vyu vw gqy dcl kx ij sz bd ao pq mw ir'.split()
TWICE=set('mn nm rn nr nn mm ll il li ti it rr ii rm mr ri ir lt tl un nu hn vv ss ee oo fl fi tt jj ij'.split())
JOINED=(('rn','m'),('cl','d'),('vv','w'),('ii','u'),('li','h'),('lc','k'),('nn','m'),('ni','m'),('in','m'))
LOUD='ef do oq cg pr'.split() # parecidas so em maiusculas
def pairs(*groups):
    near=collections.defaultdict(set)
    for g in groups:
        for a in g: near[a]|=set(g)-{a}
    return near
near={False:pairs(*ALIKE),True:pairs(*ALIKE,*LOUD)}

# As palavras pequenas, que ligam as outras: so com elas se separa o que veio grudado.
SMALL=set('''the and you for not are was his her him she who how why can did get got had has let may now one our out say see too two all any but way new off own ask put yes yet of in on to is it he we me my be do go no so up at
as if by or an us am this that with from have will what when then than they them your just like know want need here there where were been being would could should about into over even ever never always still only really again
tonight today tomorrow think thought going because before after must might does more much very some please make take come back down finally actually myself yourself himself herself itself these those their which while until
since every other said tell told look right well also already maybe each such both same another without everything something nothing anything someone everyone anyone nobody somebody everybody between through around against
during under together though although enough'''.split())
# Depois de quais o "a" sozinho gruda: "sucha".
LEADS=set('such what have had make take give got with like just that need want find wait half quite only were buy tell into than is was not for of in on as at'.split())

# Giria de quadrinho, jogo e internet, e nomes, que aparecem pouco nas frases e a regra trocaria.
OWN=set('''nerf nerfs nerfed debuff debuffs aggro mobs noob noobs newb gacha manhwa manhua mangas webtoon webtoons isekai senpai kouhai oppa hyung noona unnie ahjussi chaebol murim jutsu chakra yandere
tsundere kuudere waifu husbando otaku weeb weebs simp simps simping yeet yeeted cringe bruh bros rizz copium hopium poggers sheesh vibing stan stans stanning shipper fanfic fanfics fanart cosplay doujin mangaka ikemen
bishie nakama yokai kitsune naver kakao lezhin webnovel shinigami shonen shoujo seinen josei ecchi lich liches gnoll gnolls kobold kobolds wyvern wyverns elven dwarven drow necro mage mages archmage tanky healers respawn respawns respawned grindy
lootbox procs procced crit crits metas hotfix devs admins mods modded sidequest speedrun hitbox hitstun ragequit gank ganked ganking kiting raider raiders guildmaster mana lvls statted skillset reroll rerolls regressor
regressors transmigrator villainess archduke margrave viscount viscountess ducal selfie selfies retweet repost reposted reposts upvote upvotes downvote downvotes subreddit subreddits redditor redditors lurker lurkers
shitpost tldr fomo yolo goated lowkey highkey deadass finna gonna wanna gotta kinda sorta dunno lemme gimme outta tiktok insta youtuber vlog vlogger podcast influencer influencers unfollow unfriend ramen kimchi bibimbap
tteokbokki soju bento onigiri mochi boba matcha katana wakizashi shuriken kunai nunchaku tatami futon yukata hanbok argh hmph tsk heh pfft psst whoa woah
jinwoo sungjin seojun minho minji haru yuna jisoo hana kira kael aria lyra elara rowan liam noah emma luna seraphina aurelia cassian lucian damien adrian dorian caelum rhea freya astrid sigrid ragnar bjorn leif kaito
haruto sakura naruto sasuke hinata itachi luffy zoro nami usopp sanji goku vegeta gohan frieza ichigo rukia aizen eren mikasa levi armin tanjiro nezuko zenitsu inosuke gojo geto sukuna megumi nobara denji makima asta
yuno noelle natsu erza rimuru veldora shion benimaru ainz albedo shalltear subaru emilia beatrice kazuto asuna kirito merlin gawain lancelot percival galahad mordred morgana tristan isolde siegfried thor loki odin
heimdall zeus hera ares athena apollo hermes hades poseidon dokja hyunsung heewon jihye suho eunwoo chanwoo jungkook namjoon hoseok yoongi seokjin jimin hyunwoo jaehyun sangwoo minseok soyeon nayeon jihyo sana momo
dahyun astarion shadowheart laezel karlach geralt yennefer triss ciri vesemir ellie joel kratos atreus mimir brok sindri aloy ganon zelda midna mario luigi bowser yoshi toad wario kirby samus ness sephiroth tifa aerith
barret yuffie zidane tidus rikku auron noctis dina gale'''.split())

def part(job):
    f,k,n=job; talk=f.startswith('falas:'); low=collections.Counter(); cap=collections.Counter()
    for i,l in enumerate(open(f.removeprefix('falas:'),encoding='utf-8')):
        if i%n!=k: continue
        for j,t in enumerate(WORD.findall(l.split('\t')[1] if talk else l)):
            if t.islower(): low[t]+=1
            elif j and t[1:].islower() or t.isupper() and not l.isupper(): cap[t.lower()]+=1 # nome, ou sigla
    return low,cap

def reads(w,loud=False):
    r=set()
    for i,c in enumerate(w):
        for b in near[loud][c]: r.add(w[:i]+b+w[i+1:])
        if w[i:i+2] in TWICE: r.add(w[:i]+w[i+1:]); r.add(w[:i+1]+w[i+2:])
        if i: r.add(w[:i-1]+c+w[i-1]+w[i+1:])
        for a,b in JOINED:
            if w.startswith(a,i): r.add(w[:i]+b+w[i+len(a):])
            if w.startswith(b,i): r.add(w[:i]+a+w[i+1:])
    for i in range(1,len(w)+1):
        for c in 'iltrfj' if len(w)<5 else 'abcdefghijklmnopqrstuvwxyz': r.add(w[:i]+c+w[i:])
    r.discard(w); return r

def grade(n): return min(25,int(2*math.log2(n/COMMON)))

# As partes de uma palavra grudada: de duas a quatro, as menos que der, todas pequenas (glue) ou uma delas comum.
def parts(w,glue):
    best=None
    def go(at,said,free):
        nonlocal best
        if at==len(w):
            if len(said)>1 and (best is None or (len(said),-min(map(len,said)))<(len(best),-min(map(len,best)))): best=said
            return
        if len(said)==4: return
        for end in range(at+1,len(w)+1):
            p=w[at:end]
            if p in SMALL or p=='i' and at==0 or p=='a' and end==len(w) and said and said[-1] in LEADS: go(end,said+[p],free)
            elif free and end-at>3 and common.get(p,-1)>=10: go(end,said+[p],False)
    go(0,[],not glue)
    return None if not best or len(best)==2 and best[0]==best[1] or best[0]=='i' and best[1] not in SMALL else best

def cut(w,glue): return None if len(w)<4 or glue and w.endswith('in') and w+'g' in common else parts(w,glue)

def mended(w,loud=False):
    r=sorted(((common[x],x) for x in reads(w,loud) if x in common),reverse=True)
    return None if not r or len(r)>1 and r[0][0]-r[1][0]<RATIO else r[0][1]

# Uma palavra de verdade que so aparece com um pedaco a mais: "impassible", "flaying".
def built(w):
    for e in 's es ed d ing er ers ly ness less y r ish able'.split():
        if w.endswith(e) and any(len(x)>=4 and low[x]>=200 for x in (w[:-len(e)],w[:-len(e)]+'e')): return True
    return any(w.startswith(e) and len(w)-len(e)>=4 and low[w[len(e):]]>=1000 for e in 'un re non over super anti pre mis out under'.split()) or \
        any(low[w[:i]]>=5000 and low[w[i:]]>=5000 for i in range(3,len(w)-2))

def kept(w):
    # "thinkin": quem fala come o "g", e so isso falta.
    if w.endswith('in') and w+'g' in common and w not in real and cap[w]*2<low[w]: return False
    glued=cut(w,True); p=glued or cut(w,False)
    if p and (w in real or w in OWN or cap[w]>=15 or cap[w]>=3 and cap[w]*2>=low[w] and not (len(p)==2 and {*p}&{'the','and','of','you','is','are','to'}) or len(p)>2 and low[w]>9): return True
    x=not glued and (mended(w) or mended(w,True))
    if not x: return False
    if w in OWN: return True
    # "lsland", "lnstead": o I lido como L, e nunca uma palavra.
    if w[0]=='l' and w[1] in 'bcdfghjkmnpqrstvwxz' and x[0]=='i': return False
    n=low[w]+cap[w]
    return w in real and n>=2 or cap[w]>=15 or n>=30 and low[x]<150*n or len(w)==4 and n>=4 or n>=3 and built(w) and low[x]<3000*n

if __name__=='__main__':
    real={w.strip() for w in open(sys.argv[1])}; low=collections.Counter(); cap=collections.Counter()
    with multiprocessing.Pool() as p:
        for a,b in p.imap_unordered(part,[(f,k,8) for f in sys.argv[2:] for k in range(8)]): low.update(a); cap.update(b)
    common={w:grade(n) for w,n in low.items() if n>=COMMON and len(w)>3 and w.isalpha() and (w in real or n>=6000)}
    rest=[w for w in {*low,*cap,*OWN} if len(w)>3 and w.isalpha() and w not in common and (low[w]+cap[w]>1 or w in OWN)]
    with multiprocessing.Pool() as p: rare=[w for w,k in zip(rest,p.map(kept,rest,2000)) if k]
    sys.stdout.write('\n'.join(sorted([w+chr(65+g) for w,g in common.items()]+rare,key=lambda x:x.rstrip('ABCDEFGHIJKLMNOPQRSTUVWXYZ'))))
    print(len(common),'comuns,',len(rare),'que ficam como estao',file=sys.stderr)
