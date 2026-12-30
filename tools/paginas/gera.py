# Paginas parecidas com as que se le num celular (1080x2340), com o texto certo de cada balao em verdade.json. Tudo inventado aqui.
import json,random,math,sys
from PIL import Image,ImageDraw,ImageFont,ImageFilter,ImageOps,ImageEnhance
import numpy as np
from skimage import data
F='/home/claude/lab/f/ttf/%s.ttf'
def font(n,s): return ImageFont.truetype(F%n.replace('@','-latin-') if '@' in n else F%n,s)
NAMES=dict(neue='comic-neue-latin-700-normal',neuei='comic-neue-latin-700-italic',relief='comic-relief-latin-700-normal',reliefn='comic-relief-latin-400-normal',hand='patrick-hand-latin-400-normal',kalam='kalam-latin-700-normal',bang='bangers-latin-400-normal',lucky='luckiest-guy-latin-400-normal',marker='permanent-marker-latin-400-normal',turn='walter-turncoat-latin-400-normal',short='short-stack-latin-400-normal',soon='coming-soon-latin-400-normal',arch='architects-daughter-latin-400-normal',anton='anton-latin-400-normal',rob='roboto-latin-400-normal',robm='roboto-latin-500-normal',robb='roboto-latin-700-normal',serif='noto-serif-latin-400-normal',serifb='noto-serif-latin-700-normal',play='playpen-sans-latin-600-normal',carter='carter-one-latin-400-normal',gochi='gochi-hand-latin-400-normal',russo='russo-one-latin-400-normal')
W,H=1080,2340
R=random.Random(7)
ART=[data.astronaut(),data.coffee(),data.chelsea(),data.rocket(),data.cat() if hasattr(data,'cat') else data.astronaut()]
def art(i,w,h,tint=None,gray=False,k=5):
    a=Image.fromarray(ART[i%len(ART)]).convert('RGB'); a=ImageOps.fit(a,(w,h),centering=(.5,.3)); a=a.filter(ImageFilter.MedianFilter(7)); a=ImageOps.posterize(a,4).filter(ImageFilter.SMOOTH)
    e=ImageOps.invert(ImageOps.grayscale(a).filter(ImageFilter.FIND_EDGES)).point(lambda v:0 if v<205 else 255).convert('RGB')
    a=Image.blend(a,Image.composite(a,Image.new('RGB',a.size,(20,20,30)),e.convert('L')),.7)
    if tint: a=Image.blend(a,Image.new('RGB',a.size,tint),.35)
    if gray:
        g=ImageOps.grayscale(a); n=np.array(g).astype(int); y,x=np.mgrid[:h,:w]; t=((x%6<3)==(y%6<3))*40-20; g=Image.fromarray(np.clip(n+t*(n<190)*(n>60),0,255).astype('uint8')); a=g.convert('RGB')
    return a
class Page:
    def __init__(s,name,bg=(255,255,255)): s.name=name; s.im=Image.new('RGB',(W,H),bg); s.d=ImageDraw.Draw(s.im); s.t=[]
    def panel(s,x,y,w,h,i,**k): s.im.paste(art(i,w,h,**k),(x,y)); s.d=ImageDraw.Draw(s.im)
    def lines(s,cx,cy,text,f,fill,gap=1.12,stroke=0,sf=None,align='c',kind='fala',angle=0,note=True,x0=None):
        ls=text.split('\n'); asc,desc=f.getmetrics(); lh=int(f.size*gap); hh=lh*len(ls); ww=max(f.getlength(l) for l in ls)
        if angle:
            t=Image.new('RGBA',(int(ww)+80,hh+80),(0,0,0,0)); d=ImageDraw.Draw(t)
            for n,l in enumerate(ls): d.text((t.width/2,40+n*lh+lh/2),l,font=f,fill=fill,anchor='mm',stroke_width=stroke,stroke_fill=sf)
            t=t.rotate(angle,expand=True,resample=Image.BICUBIC); s.im.paste(t,(int(cx-t.width/2),int(cy-t.height/2)),t); s.d=ImageDraw.Draw(s.im)
        else:
            for n,l in enumerate(ls):
                y=cy-hh/2+n*lh+lh/2
                if align=='c': s.d.text((cx,y),l,font=f,fill=fill,anchor='mm',stroke_width=stroke,stroke_fill=sf)
                else: s.d.text((x0,y),l,font=f,fill=fill,anchor='lm',stroke_width=stroke,stroke_fill=sf)
        b=(cx-ww/2 if align=='c' else x0,cy-hh/2,ww,hh)
        if note: s.t.append(dict(text=text.replace('-\n','').replace('\n',' '),lines=len(ls),box=[int(v) for v in b],kind=kind))
        return b
    def balloon(s,cx,cy,text,f,fill=(255,255,255),ink=(0,0,0),line=(0,0,0),shape='oval',tail=None,gap=1.12,pad=None,**k):
        ls=text.split('\n'); lh=int(f.size*gap); hh=lh*len(ls); ww=max(f.getlength(l) for l in ls); p=pad or f.size*.9
        rx=ww/2*1.2+p; ry=hh/2*1.25+p; o=5
        if tail: s.d.polygon([(cx-26,cy+ry*.6),(cx+26,cy+ry*.6),tail],fill=fill,outline=line)
        if shape=='oval': s.d.ellipse((cx-rx,cy-ry,cx+rx,cy+ry),fill=fill,outline=line,width=o)
        elif shape=='box': s.d.rectangle((cx-ww/2-p,cy-hh/2-p*.7,cx+ww/2+p,cy+hh/2+p*.7),fill=fill,outline=line,width=o)
        elif shape=='round': s.d.rounded_rectangle((cx-ww/2-p,cy-hh/2-p*.8,cx+ww/2+p,cy+hh/2+p*.8),radius=int(p*1.3),fill=fill,outline=line,width=o)
        elif shape=='spike':
            q=[]; n=26
            for i in range(n*2):
                a=math.pi*i/n; r=1.34 if i%2 else 1.02; r*=R.uniform(.93,1.07); q.append((cx+rx*r*math.cos(a),cy+ry*r*math.sin(a)))
            s.d.polygon(q,fill=fill,outline=line); s.d.line(q+[q[0]],fill=line,width=o)
        s.lines(cx,cy,text,f,ink,gap,**k)
    def save(s,q=82,small=None):
        im=s.im
        if small: im=im.resize((small,H*small//W),Image.LANCZOS)
        im.save(f'{OUT}/{s.name}.jpg',quality=q); im=Image.open(f'{OUT}/{s.name}.jpg').convert('RGB')
        if small: im=im.resize((W,H),Image.BICUBIC); im.save(f'{OUT}/{s.name}.jpg',quality=92)
        ALL[s.name]=s.t
    def bars(s,dark=False):
        c=(18,18,20) if dark else (255,255,255); i=(230,230,230) if dark else (40,40,40)
        s.d.rectangle((0,0,W,170),fill=c); f=font(NAMES['robm'],34); s.d.text((40,28),'14:32',font=f,fill=i); g=font(NAMES['rob'],38)
        s.d.rounded_rectangle((90,82,870,156),radius=37,fill=(45,45,50) if dark else (238,240,243)); s.d.text((130,97),'manhwalivre.net/ler/cap-12',font=g,fill=i); s.t.append(dict(text='manhwalivre.net/ler/cap-12',lines=1,box=[130,97,500,40],kind='url'))
def n(k,s): return font(NAMES[k],s)
OUT=sys.argv[1]; ALL={}
# 1 baloes brancos comuns, maiusculas
p=Page('01-comum'); p.panel(0,170,W,1000,0); p.panel(0,1230,W,1110,1); p.bars()
p.balloon(300,360,"WHERE HAVE\nYOU BEEN?\nI LOOKED FOR\nYOU ALL NIGHT!",n('neue',40),tail=(420,620)); p.balloon(820,640,"I'M FINE.\nIT'S JUST\nA SCRATCH.",n('neue',40)); p.balloon(760,1010,"HUH?",n('neue',44))
p.balloon(310,1450,"YOU'RE STILL\nAN E-RANK,\nAREN'T YOU?",n('relief',38)); p.balloon(790,1720,"SO WHAT\nIF I AM?",n('relief',38)); p.balloon(330,2050,"THERE'S NO WAY\nI'D LOSE TO\nSOMEONE LIKE\nYOU.",n('relief',38)); p.balloon(860,2110,"TCH.",n('relief',40)); p.save()
# 2 baloes pretos, grito, tremido
p=Page('02-grito',(12,12,16)); p.panel(0,170,W,1500,3,tint=(60,0,60)); p.bars(True)
p.balloon(560,420,"GET AWAY\nFROM HER!!",n('lucky',84),shape='spike'); p.balloon(320,960,"YOU SHOULD\nHAVE STAYED\nIN THE GATE,\nHUMAN...",n('turn',40),fill=(8,8,12),ink=(255,255,255),line=(180,30,30)); p.balloon(800,1300,"W-WAIT!\nPLEASE\nSPARE ME!",n('neuei',44)); 
p.lines(540,1850,"THAT DAY, I MADE A PROMISE\nI COULD NEVER TAKE BACK.",n('neue',44),(255,255,255)); p.lines(540,2150,"DAMN IT...",n('neuei',40),(200,200,200)); p.save()
# 3 janelas de sistema
p=Page('03-sistema',(6,8,20)); p.panel(0,170,W,2170,3,tint=(0,10,60)); p.bars(True)
def window(y,h,title,body,f=36):
    a=Image.new('RGBA',(920,h),(10,40,90,205)); d=ImageDraw.Draw(a); d.rectangle((0,0,919,h-1),outline=(90,200,255,255),width=4); d.rectangle((10,10,909,h-11),outline=(90,200,255,120),width=2); p.im.paste(a,(80,y),a); p.d=ImageDraw.Draw(p.im)
    if title: p.lines(540,y+70,title,n('russo',46),(150,225,255),kind='titulo')
    p.lines(540,y+h/2+(45 if title else 0),body,n('robm',f),(235,248,255),1.45,kind='sistema')
window(300,420,"QUEST INFO","DAILY QUEST: STRENGTH TRAINING\nHAS ARRIVED.\nFAILURE TO COMPLETE IT WILL\nRESULT IN A PENALTY."); window(860,200,None,"[YOU HAVE LEVELED UP!]",44); window(1200,320,None,"YOU HAVE ACQUIRED THE\nQUALIFICATIONS TO BE A PLAYER.\nWILL YOU ACCEPT?",38)
p.lines(330,1720,"YES",n('russo',44),(150,225,255),kind='botao'); p.lines(750,1720,"NO",n('russo',44),(150,225,255),kind='botao'); p.balloon(540,2020,"COULD IT BE...\nTHAT I'M THE\nONLY ONE WHO\nCAN SEE THIS?",n('neue',40)); p.save()
# 4 narracao direto no desenho com contorno
p=Page('04-narracao'); p.panel(0,170,W,2170,1); p.bars()
p.lines(540,420,"IT'S BEEN TEN YEARS SINCE\nTHE GATES FIRST APPEARED.",n('neue',46),(255,255,255),stroke=6,sf=(0,0,0),kind='narracao'); p.lines(330,980,"AND YET\nNOTHING HAS\nCHANGED.",n('kalam',50),(0,0,0),stroke=6,sf=(255,255,255),kind='narracao'); p.lines(720,1500,"MY NAME IS SEO-JUN.",n('neue',42),(255,255,255),stroke=5,sf=(20,20,60),kind='narracao')
p.balloon(400,1880,"HYUNG, WHAT\nARE WE GOING\nTO DO?",n('neue',40),shape='round'); p.lines(830,2140,"BOOM!",n('bang',170),(255,220,60),stroke=12,sf=(160,20,0),kind='som',angle=12); p.save()
# 5 letra miuda e imagem ruim
p=Page('05-miudo'); p.panel(30,190,1020,700,0); p.panel(30,930,500,680,4); p.panel(550,930,500,680,1); p.panel(30,1650,1020,660,3); p.bars()
p.balloon(270,360,"MY LADY, THE DUKE\nHAS ARRIVED.",n('neue',27)); p.balloon(820,520,"ALREADY? TELL HIM\nI'M NOT FEELING\nWELL TODAY.",n('neue',27)); p.balloon(280,1090,"I'VE BEEN REBORN\nAS THE VILLAINESS\nIN A NOVEL I READ\nBEFORE I DIED.",n('neue',25)); p.balloon(800,1420,"THIS TIME,\nI WON'T LET\nTHEM USE ME.",n('neue',26)); p.balloon(300,1830,"THE NORTHERN DUKE IS\nSAID TO BE A MONSTER\nON THE BATTLEFIELD.",n('neue',26)); p.balloon(830,2150,"...I SEE.",n('neue',26)); p.save(60,640)
# 6 letra de mao, minusculas
p=Page('06-mao',(255,250,245)); p.panel(0,170,W,900,4); p.panel(0,1150,W,1190,0); p.bars()
p.balloon(320,420,"Wait, are you\nserious right\nnow?",n('hand',50),shape='round'); p.balloon(780,800,"I never said\nI liked him!",n('gochi',52)); p.balloon(300,1400,"Mother is in the\nhospital and we're\nout of money.",n('arch',38)); p.balloon(800,1700,"Leave it\nto me!",n('kalam',50)); p.lines(300,1960,"(he's so annoying...)",n('soon',36),(20,20,20),stroke=5,sf=(255,255,255),kind='aparte'); p.balloon(720,2160,"See you tomorrow\nat school!",n('short',36),shape='round'); p.save()
# 7 baloes colados, duplos e na beira
p=Page('07-colados'); p.panel(0,170,W,1080,1); p.panel(0,1300,W,1040,0); p.bars()
p.balloon(330,400,"THE GUILD MASTER\nWANTS TO SEE YOU.",n('neue',38)); p.balloon(560,590,"NOW.",n('neue',42)); p.balloon(210,900,"WHY ARE\nYOU\nCRYING?",n('neue',40),shape='oval'); p.balloon(830,880,"IT'S NONE\nOF YOUR\nBUSINESS.",n('neue',40)); p.balloon(860,1110,"GO HOME.",n('neue',40)); p.balloon(300,1500,"YOU SAVED\nMY LIFE.",n('relief',40)); p.balloon(470,1690,"I OWE\nYOU ONE.",n('relief',40)); p.balloon(840,1960,"KNOCK\nIT OFF.",n('relief',42)); p.balloon(280,2300,"STAY BACK!\nIT'S A TRAP!",n('relief',40)); p.save()
# 8 manga preto e branco
p=Page('08-manga'); p.panel(30,200,1020,640,0,gray=True); p.panel(30,870,500,700,4,gray=True); p.panel(560,870,490,700,3,gray=True); p.panel(30,1600,1020,710,1,gray=True); p.bars()
for a in ((30,200,1050,840),(30,870,530,1570),(560,870,1050,1570),(30,1600,1050,2310)): p.d.rectangle(a,outline=(0,0,0),width=6)
p.balloon(880,400,"DID YOU\nREALLY\nTHINK YOU\nCOULD GET\nAWAY\nWITH IT?",n('neue',32)); p.balloon(180,330,"HE TOOK\nTHE BAIT.",n('neue',32)); p.balloon(170,1060,"SORRY,\nI OVER-\nSLEPT.",n('neue',34)); p.balloon(920,1090,"YOU'RE\nLATE.",n('neue',34)); p.balloon(690,1450,"WHAT DO YOU\nTAKE ME FOR?",n('neue',32)); p.balloon(840,1800,"IS THAT ALL\nYOU'VE GOT?",n('neue',36),shape='spike'); p.balloon(230,2150,"THE SWORD IS\nREACTING TO\nHIS BLOOD.",n('neue',34),shape='box'); p.save()
# 9 rede social com titulos, telefone em portugues
def ui(p,x,y,t,k='rob',s=34,c=(110,110,115),kind='menu'): p.lines(0,y,t,n(k,s),c,1.3,align='l',x0=x,kind=kind)
p=Page('09-posts',(244,245,247)); p.d.rectangle((0,0,W,190),fill=(255,255,255)); ui(p,60,60,'14:32','robm',34,(30,30,30)); ui(p,60,140,'Início','robb',50,(20,20,20)); ui(p,720,140,'Pesquisar'); 
y=220
for who,when,title,body in (("r/manhwa","há 3 h","Season 2 release date confirmed",None),("r/pics","há 5 h","Homemade ramen from scratch","Took me two days, but the broth\nwas worth it."),("r/news","há 1 h","Breaking: Strong earthquake hits\nnorthern Japan",None),("r/books","há 8 h","10 books everyone should read\nbefore turning 30","Number four completely changed the way\nI see my own family."),("r/gaming","há 2 h","Top 5 hidden gems on Steam",None)):
    nl=title.count('\n')+1; bl=body.count('\n')+1 if body else 0; hh=230+nl*62+bl*50; p.d.rectangle((0,y,W,y+hh),fill=(255,255,255)); p.d.ellipse((40,y+30,96,y+86),fill=(R.randrange(255),120,200)); ui(p,116,y+58,who+' • '+when,'rob',32); ui(p,40,y+100+nl*31,title,'robb',46,(20,22,26),'titulo')
    if body: ui(p,40,y+115+nl*62+bl*25,body,'rob',36,(60,62,66),'texto')
    ui(p,60,y+hh-50,'Curtir'); ui(p,330,y+hh-50,'Comentar'); ui(p,680,y+hh-50,'Compartilhar'); y+=hh+16
p.save(92)
# 10 rede social escura e texto dentro das fotos
p=Page('10-imagens',(0,0,0)); ui(p,60,60,'14:32','robm',34,(240,240,240)); ui(p,60,130,'Para você','robb',46,(255,255,255)); p.panel(0,190,W,900,2)
p.lines(540,290,"WHEN YOU SAY ONE MORE EPISODE",n('anton',64),(255,255,255),stroke=6,sf=(0,0,0),kind='meme'); p.lines(540,1000,"AND SUDDENLY IT'S 5 AM",n('anton',70),(255,255,255),stroke=6,sf=(0,0,0),kind='meme'); ui(p,40,1140,'Curtido por ana e outras pessoas','robm',34,(240,240,240)); ui(p,40,1195,'maya  Story of my life','rob',36,(240,240,240),'texto')
a=art(3,W,900); g=Image.new('L',(W,900)); g.putdata([int(210*max(0,(yy-350)/550)) for yy in range(900) for _ in range(W)]); a.paste(Image.new('RGB',a.size,(0,0,0)),(0,0),g); p.im.paste(a,(0,1260)); p.d=ImageDraw.Draw(p.im)
p.lines(0,1890,"NASA reveals stunning images\nof Jupiter",n('serifb',62),(255,255,255),1.25,align='l',x0=50,kind='titulo'); p.lines(0,2060,"The photos took eleven years to arrive.",n('rob',40),(225,225,225),align='l',x0=50,kind='texto'); ui(p,40,2220,'Curtir','rob',34,(200,200,200)); ui(p,330,2220,'Enviar','rob',34,(200,200,200)); p.save(85)
# 11 quadrinho colorido americano: caixas amarelas, letra apertada
p=Page('11-caixas'); p.panel(0,170,W,1080,0,tint=(120,20,20)); p.panel(0,1280,W,1060,3,tint=(0,60,60)); p.bars()
p.balloon(330,300,"MEANWHILE, ON THE\nOTHER SIDE OF TOWN...",n('neuei',36),fill=(255,236,150),shape='box',gap=1.02); p.balloon(760,620,"EVERYONE, GET\nDOWN! THE WHOLE\nBUILDING IS\nCOMING APART!",n('neue',38),gap=1.0); p.balloon(280,1010,"MY HEAD\nIS KILLING\nME...",n('neue',36),gap=1.0); p.balloon(760,1430,"LONG TIME\nNO SEE,\nOLD FRIEND.",n('neue',38),gap=1.0); p.balloon(330,1780,"HOLD ON... SOMETHING'S\nNOT RIGHT.",n('neue',36),gap=1.0); p.balloon(740,2130,"I'LL TAKE IT\nFROM HERE.",n('neue',40),gap=1.0); p.save()
# 12 inclinado, colorido, degrade
p=Page('12-estilo'); p.panel(0,170,W,2170,4,tint=(200,120,220)); p.bars()
def grad(cx,cy,text,f,c1,c2,ink):
    ww=max(f.getlength(l) for l in text.split('\n')); w=int(ww*1.35+120); h=int(f.size*1.15*len(text.split('\n'))*1.5+110); b=Image.new('RGB',(w,h)); b.putdata([tuple(int(c1[k]+(c2[k]-c1[k])*yy/h) for k in range(3)) for yy in range(h) for _ in range(w)]); m=Image.new('L',(w,h)); ImageDraw.Draw(m).ellipse((0,0,w-1,h-1),fill=255); m=m.filter(ImageFilter.GaussianBlur(7)); p.im.paste(b,(int(cx-w/2),int(cy-h/2)),m); p.d=ImageDraw.Draw(p.im); p.lines(cx,cy,text,f,ink)
grad(330,420,"I LIKE YOU.\nI ALWAYS HAVE.",n('play',42),(255,220,235),(255,170,205),(120,20,70)); grad(770,800,"...WHAT DID\nYOU JUST SAY?",n('play',40),(225,240,255),(150,190,250),(20,40,110)); p.lines(300,1180,"ARE YOU PICKING\nA FIGHT WITH ME?!",n('marker',54),(255,255,255),stroke=8,sf=(180,0,30),angle=8,kind='grito'); p.balloon(780,1500,"LET GO\nOF ME!",n('bang',80)); p.balloon(330,1830,"THAT BASTARD IS\nSTRONGER THAN\nHE LOOKS.",n('carter',38)); p.lines(720,2150,"HOW DARE YOU LAY A HAND\nON THE YOUNG MASTER!",n('neuei',44),(255,60,60),stroke=6,sf=(255,255,255),angle=-6,kind='grito'); p.save()
json.dump(ALL,open(f'{OUT}/verdade.json','w'),indent=0)
print({k:len(v) for k,v in ALL.items()})
