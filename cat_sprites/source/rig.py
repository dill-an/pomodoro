from PIL import Image, ImageDraw
import numpy as np, math, json
N=64
C=dict(o='#4a2c2a',f='#ffe9c9',s='#f2c795',d='#d99a62',w='#fffaf0',p='#f59a9a',b='#ffb9a3',e='#2b1b24',r='#e5423b',R='#b02a30',g='#4f9d4a',h='#ff8d7a',m='#8c2f39',y='#ffd24d',u='#6fb7e8',z='#7f8fc9')
C={k:tuple(int(v[i:i+2],16) for i in(1,3,5))+(255,) for k,v in C.items()}
YY,XX=np.mgrid[0:N,0:N].astype(float)
def Z(): return np.zeros((N,N),bool)
def sh(m,dx,dy):
    r=np.zeros_like(m)
    r[max(dy,0):N+min(dy,0),max(dx,0):N+min(dx,0)]=m[max(-dy,0):N-max(dy,0),max(-dx,0):N-max(dx,0)]; return r
def seg(a,b,r):
    (ax,ay),(bx,by)=a,b; vx,vy=bx-ax,by-ay; L=vx*vx+vy*vy or 1e-9
    t=np.clip(((XX-ax)*vx+(YY-ay)*vy)/L,0,1)
    return np.hypot(XX-ax-t*vx,YY-ay-t*vy)<=r
def ell(cx,cy,rx,ry,n=2.0): return (abs((XX-cx)/rx)**n+abs((YY-cy)/ry)**n)<=1
class Cv:
    def __init__(s): s.im=np.zeros((N,N,4),np.uint8)
    def paint(s,m,k): s.im[m]=C[k]
    def part(s,m,fill='f',shade='s',sx=-1,sy=-2):
        o=m|sh(m,1,0)|sh(m,-1,0)|sh(m,0,1)|sh(m,0,-1)
        s.paint(o,'o'); s.paint(m,fill); s.paint(m&~sh(m,sx,sy),shade)
    def px(s,k,pts,ox=0,oy=0,clip=None):
        for x,y in pts:
            x=int(x+ox);y=int(y+oy)
            if 0<=x<N and 0<=y<N and (clip is None or clip[y,x]): s.im[y,x]=C[k]
def rows(y0,sp,ox=0,oy=0):
    m=Z()
    for i,(a,b) in enumerate(sp):
        y=y0+i+oy
        if 0<=y<N: m[y,max(a+ox,0):max(b+ox+1,0)]=1
    return m
def mir(p): return p+[(47-x,y) for x,y in p]
def flip(sp): return [(47-b,47-a) for a,b in sp]

EAR=dict(
 up=(5,[(12,13),(12,14),(11,15),(11,16),(11,17),(11,18),(11,18),(11,19),(11,19)]),
 perk=(4,[(12,13),(12,13),(12,14),(11,15),(11,16),(11,17),(11,18),(11,18),(11,19),(11,19)]),
 bend=(7,[(12,16),(11,17),(11,17),(11,18),(11,18),(11,19),(11,19)]),
 curl=(8,[(12,17),(11,18),(11,18),(11,18),(11,19),(11,19)]),
 back=(9,[(6,9),(3,14),(4,17),(6,18),(8,18),(10,18)]),
 droop=(7,[(9,11),(9,14),(9,16),(10,17),(10,18),(11,18),(11,19)]))
PINK=dict(up=[(13,8)]+[(x,y) for y,b in((9,14),(10,15),(11,15),(12,14)) for x in range(13,b+1)],
 bend=[(13,y) for y in(10,11,12)]+[(14,11),(14,12),(15,12),(16,11)],
 curl=[(12,11),(12,12),(13,13),(12,13),(17,12),(17,11)],
 back=[(x,11) for x in range(7,14)]+[(x,12) for x in range(9,14)],
 droop=[(12,10),(12,11),(13,11),(13,12),(14,12)])
PINK['perk']=PINK['up']+[(13,7)]
FLAP=dict(bend=(7,[(12,16),(13,16),(14,15)]),curl=(8,[(12,17),(12,17),(13,17),(14,17),(15,16)]))

def head(c,ox,oy,eyes='open',mouth='cat',ears=('up','up'),turn=0,puff=False,collar=True,look=0,blush=True):
    """origin: head occupies x10..37, y5..28 of a 48-grid; ox,oy offset it"""
    ox=int(round(ox));oy=int(round(oy))
    if collar:
        cm=rows(29,[(17,30),(18,29)],ox+int(np.sign(turn)),oy); c.part(cm,'r','R',0,-1)
    hd=rows(10,[(24-w,23+w) for w in [6,9,11,12,13,13,13,14,14,14,14,14,14,14,13,13,12,10,7]],ox,oy)
    for i,e in enumerate(ears):
        y0,sp=EAR[e]; hd|=rows(y0,flip(sp) if i else sp,ox,oy)
    if puff:
        for y,w in((18,2),(19,1),(22,3),(23,2),(24,1),(26,2),(25,1)):
            hd|=rows(y,[(10-w,37+w)],ox,oy)
    c.part(hd,sx=0)
    for i,e in enumerate(ears):
        f=(lambda p:[(47-x,y) for x,y in p]) if i else (lambda p:p)
        c.px('p',f(PINK[e]),ox,oy,hd)
        if e in FLAP:
            y0,sp=FLAP[e]; m=rows(y0,flip(sp) if i else sp,ox,oy)
            o=(m|sh(m,1,0)|sh(m,-1,0)|sh(m,0,1))&hd; c.paint(o,'o'); c.paint(m,'s')
            c.paint(m&~sh(m,0,1),'d')
    X=ox+turn
    st=turn//2
    c.px('d',[(x,y) for x in(23,24) for y in range(10,15)],ox+st,oy,hd)
    c.px('d',mir([(20,11),(20,12),(20,13),(19,11),(19,12)]),ox+st,oy,hd)
    if turn<3: c.px('d',[(47-x,y) for x,y in((10,20),(11,20),(12,20),(10,23),(11,23))],ox,oy,hd)
    if turn>-3: c.px('d',[(10,20),(11,20),(12,20),(10,23),(11,23)],ox,oy,hd)
    for y,a in {22:21,23:20,24:19,25:20,26:21}.items(): c.px('w',[(x,y) for x in range(a,48-a)],X,oy,hd)
    E=[(x,y) for y in range(18,23) for x in range(15,19) if not(y in(18,22) and x in(15,18))]
    if eyes in('open','half'):
        c.px('e',mir(E),X,oy,hd)
        for x0 in(15,29): c.px('w',[(x0+1,18),(x0+1,19),(x0+2,19),(x0+2,21)],X,oy,hd)
        if eyes=='half':
            c.px('f',mir([(x,y) for x in range(15,19) for y in(18,19)]),X,oy,hd)
            c.px('e',mir([(x,20) for x in range(14,20)]),X,oy,hd)
    elif eyes=='happy':
        c.px('e',mir([(14,21),(15,20),(15,19),(16,19),(17,19),(16,18),(17,18),(18,19),(18,20),(19,21),(14,20),(19,20)]),X,oy,hd)
    elif eyes=='closed':
        c.px('e',mir([(14,20),(15,21),(16,21),(17,21),(18,21),(19,20)]),X,oy,hd)
    elif eyes=='wide':
        m=[(x,y) for y in range(17,23) for x in range(14,20) if not(y in(17,22) and x in(14,19))]
        c.px('e',mir(m),X,oy,hd)
        c.px('w',mir([(x,y) for x in range(15,19) for y in range(18,22)]),X,oy,hd)
        c.px('e',mir([(16,19),(17,19),(16,20),(17,20)]),X,oy,hd)
    elif eyes=='angry':
        c.px('e',mir([(x,y) for y in(20,21,22) for x in range(15,19)]+[(15,19),(16,19)]),X,oy,hd)
        c.px('w',mir([(17,21)]),X,oy,hd)
        c.px('e',mir([(13,16),(14,16),(14,17),(15,17),(16,18),(15,18),(17,18),(17,19),(18,19),(19,20),(18,20),(16,17)]),X,oy,hd)
    if mouth!='hiss': c.px('p',[(23,22),(24,22)],X,oy,hd)
    if mouth=='cat': c.px('o',mir([(23,23),(22,24),(21,23)]),X,oy,hd)
    elif mouth=='smile':
        c.px('o',mir([(19,22),(20,23),(21,23),(22,23),(23,23),(20,24),(21,25),(22,26),(23,26)]),X,oy,hd)
        c.px('m',mir([(21,24),(22,24),(23,24)]),X,oy,hd); c.px('p',mir([(22,25),(23,25)]),X,oy,hd)
    elif mouth=='frown': c.px('o',mir([(23,24),(22,24),(21,25),(20,26)]),X,oy,hd)
    elif mouth=='hiss':
        c.px('p',[(23,21),(24,21)],X,oy,hd)
        c.px('o',mir([(x,22) for x in range(20,24)]+[(19,y) for y in(23,24,25)]+[(20,26)]+[(x,27) for x in(21,22,23)]),X,oy,hd)
        c.px('m',mir([(x,y) for y in(23,24,25) for x in range(20,24)]+[(x,26) for x in(21,22,23)]),X,oy,hd)
        c.px('w',mir([(21,23),(21,24)]),X,oy,hd); c.px('p',mir([(22,26),(23,26),(23,25)]),X,oy,hd)
    elif mouth=='o': c.px('m',mir([(23,24),(23,25),(22,24),(22,25)]),X,oy,hd)
    if blush and eyes!='angry': c.px('b',mir([(13,24),(14,24),(15,24),(14,25),(13,25)]),X,oy,hd)
    if collar: charm(c,ox+turn//2,oy)
def charm(c,ox,oy):
    c.part(rows(30,[(22,25),(21,26),(21,26),(21,26),(22,25)],ox,oy),'r','R',-1,-1)
    c.px('h',[(22,31)],ox,oy); c.px('g',[(22,30),(23,30),(24,30),(25,30),(23,31),(24,29),(23,29)],ox,oy)

def tail(c,pts,r=1.7,puff=0,fill='f',shade='s'):
    P=[np.array(p,float) for p in pts]; P=[2*P[0]-P[1]]+P+[2*P[-1]-P[-2]]; S=[]
    for i in range(1,len(P)-2):
        for t in np.linspace(0,1,14,endpoint=False):
            a,b,d,e=P[i-1:i+3]
            S.append(.5*((2*b)+(d-a)*t+(2*a-5*b+4*d-e)*t*t+(3*b-a-3*d+e)*t**3))
    S.append(P[-2]); n=len(S)-1
    D=np.stack([np.hypot(XX-p[0],YY-p[1]) for p in S]); near=D.argmin(0)/n
    rad=r+(puff*np.sin(np.clip(near,0,1)*math.pi*.85+.2) if puff else 0)
    if puff: rad=rad+np.where((near*n//4)%2==0,.7,-.4)
    m=D.min(0)<=rad
    c.part(m,fill,shade)
    c.paint(m&((near>.84)|((near>.55)&(near<.68))|((near>.28)&(near<.40))),'d')

def limb(c,a,b,r=2.4,far=False,paw=None,elbow=None,draw=True):
    m=seg(a,elbow,r)|seg(elbow,b,r) if elbow else seg(a,b,r)
    p=ell(b[0],b[1],*(paw or(3.2,2.4)),2.6)
    m|=p
    if draw: finish(c,m,p,far)
    return m,p
def finish(c,m,p,far=False):
    c.part(m,'s' if far else 'f','d' if far else 's'); c.paint(p,'f' if far else 'w')

def sit(c,ox=8,oy=20,drop=0,tl=None,puff=False,lift=None,tailpuff=0,**hk):
    """front-facing sitting pose; drop lowers the head (squash)"""
    B=lambda x,y:(x+ox,y+oy)
    tail(c,[(x+ox,y+oy) for x,y in(tl or TAIL0)],1.7,tailpuff)
    hw=[6,7,7,8,8,9,9,10,10,11,11,11,11,11,10]
    if drop>1: hw=[w+1 for w in hw]
    if puff: hw=[w+(1 if i%3 else 3) for i,w in enumerate(hw[:-2])]+hw[-2:]
    b=rows(28,[(24-w,23+w) for w in hw],ox,oy); c.part(b)
    c.px('d',mir([(14,35),(15,35),(16,35),(13,38),(14,38),(15,38)]),ox,oy,b)
    for y,w in((31,4),(32,4),(33,4),(34,3),(35,2),(36,1)): c.px('w',[(x,y) for x in range(24-w,24+w)],ox,oy)
    c.px('o',mir([(18,y) for y in range(36,43)]+[(23,y) for y in range(38,43)]),ox,oy)
    c.px('f',mir([(x,y) for y in range(37,42) for x in range(19,23)]),ox,oy)
    c.px('s',mir([(19,37),(19,38),(19,39)]),ox,oy)
    c.px('w',mir([(x,y) for y in(40,41,42) for x in range(19,23)]+[(14,42),(15,42),(16,42),(17,42),(15,41),(16,41)]),ox,oy)
    c.px('d',mir([(20,42),(22,42)]),ox,oy); c.px('o',mir([(x,43) for x in range(13,24)]),ox,oy)
    head(c,ox+hk.pop('hx',0),oy+drop,puff=puff,**hk)
TAIL0=[(31,41),(36,40),(39,36),(39,32),(42,30)]
def tsway(k): # k in -2..2
    return [(31,41),(36,40),(39+k*.3,36),(39+k*.8,32),(41+k*1.5,30-abs(k)*.3)]

def walkpose(c,f,bob=0,hb=0,eyes='open',mouth='cat',crouch=0,legs=None,tl=None):
    G=[(4,0),(2,0),(0,0),(-2,0),(-4,1),(-2,3),(1,4),(3,2)]
    q=lambda o:(0,0) if f is None else G[(f+o)%8]
    y=bob+crouch; t=math.sin((f or 0)/8*2*math.pi)
    w=lambda d:math.sin((f or 0)/8*2*math.pi-d)
    tail(c,tl or [(23,42+y),(17.5,45+y+.3*w(0)),(12.5,46+y+1.1*w(.8)),(8.5+.4*w(1.6),40.5+y+1.8*w(1.6)),(3,39+y+3*w(2.5))])
    def L(hx,o,far):
        dx,l=q(o); return limb(c,(hx,52+y),(hx+dx+.5,60.4-l),2.3,far,draw=far)
    L(28,4,1); L(46,6,1)
    b=ell(33,48+y,16.5,8.2,2.6); m1,p1=L(22,0,0); m2,p2=L(40,2,0)
    finish(c,b|m1|m2,p1|p2)
    for x in(24,29,34): c.px('d',[(x,40+y),(x+1,40+y),(x,41+y),(x+1,41+y),(x,42+y),(x+1,43+y),(x+1,42+y)],0,0,b)
    head(c,24,22+hb+crouch,eyes,mouth,turn=4)

def climbpose(c,f=None,dy=0,front=None,hind=None,turn=4,sway=0,hx=0,hy=0,tl=None,dx=4,**hk):
    """clinging to the wall at the cell's RIGHT edge"""
    G=[(-4,0),(-2,0),(0,0),(2,0),(4,1),(2,3),(-1,4),(-3,2)]
    q=lambda o:(0,0) if f is None else G[(f+o)%8]
    W=60.3
    fr=front or [(W-q(4)[1],40+q(4)[0]*.9),(W-q(0)[1],35+q(0)[0]*.9)]
    hi=hind or [(W-q(0)[1],54+q(0)[0]*.8),(W-q(4)[1],57+q(4)[0]*.8)]
    pw=lambda p:(2.4,3) if p[0]>54 and p[1]>5 else (3.2,2.4)
    t=math.sin((f or 0)/8*2*math.pi)
    tail(c,[(x+dx,yy) for x,yy in tl] if tl else [(x+dx,yy) for x,yy in [(40,57+dy),(34,58+dy),(29,55+dy),(25+t,50+dy),(20+t,51+2*t+dy)]])
    limb(c,(47+dx,42+dy),fr[1],2.3,True,pw(fr[1]))
    limb(c,(47+dx,53+dy),hi[0],2.5,True,pw(hi[0]))
    b=ell(45+dx+sway,48+dy,8.8,11.5,2.4)
    m,p=limb(c,(46+dx,54+dy),hi[1],3,paw=pw(hi[1]),draw=False); finish(c,b|m,p)
    for y in(47,51,55): c.px('d',[(x,y+dy) for x in range(36,41)],sway+dx,0,b)
    limb(c,(49+dx,43+dy),fr[0],2.4,False,pw(fr[0]))
    head(c,14+dx+hx,13+dy+hy,turn=turn,**hk)

def front(c,cx=32,dy=0,arms=None,legs=None,tl=None,hx=0,hy=0,behind=True,ry=10,**hk):
    """upright front-facing body (hang, fall, jump). chin at y=44+dy"""
    tail(c,tl or [(cx+4,56+dy),(cx+11,57+dy),(cx+15,53+dy),(cx+18,54+dy)])
    A=arms; Lg=legs or [(cx-5,60.4+dy),(cx+5,60.4+dy)]
    for i,a in enumerate(A):
        s=-1 if i==0 else 1
        limb(c,(cx+s*6,46+dy),a,2.3,elbow=(cx+s*11.5,37+dy) if a[1]<34+dy else None)
    b=ell(cx-.5,51+dy,8.6,ry-1,2.3); M=b.copy();P=Z()
    for i,l in enumerate(Lg):
        s=-1 if i==0 else 1; m,p=limb(c,(cx+s*4.5-.5,56+dy),l,2.5,paw=(3,2.6),draw=False); M|=m;P|=p
    finish(c,M,P)
    c.paint(ell(cx-.5,51+dy,4.6,6,2)&b,'w')
    c.px('d',[(cx-9,50+dy),(cx-8,50+dy),(cx-7,50+dy),(cx+8,50+dy),(cx+7,50+dy),(cx+6,50+dy),(cx-8,53+dy),(cx-7,53+dy),(cx+7,53+dy),(cx+6,53+dy)],0,0,b)
    head(c,cx-24+hx,16+dy+hy,**hk)
def hangpose(c,f=None,turn=3,lag=0,arms=None,cx=32,**hk):
    """head tucked right under the paws, so only short forearms show"""
    G=[(3,0),(1,0),(-1,0),(-3,0),(-3,1),(-1,3),(1,4),(3,2)]
    s=1 if turn>=0 else -1; q=lambda o:(0,0) if f is None else G[(f+o)%8]
    a=q(4);b=q(0)
    if arms is None: arms=[(15+s*a[0],2.4+a[1]),(48+s*b[0],2.4+b[1])]
    ph=(f or 0)/4*2*math.pi
    w=(math.sin(ph)*1.6 if f is not None else 0)+lag
    v=lambda d:(math.sin(ph-d)*1.8 if f is not None else lag*.6)
    front(c,cx,-19,arms,[(cx-5+w,44+(w>0)),(cx+4+w,44+(w<0))],
      [(cx+3,37),(cx+9+w*.5,40),(cx+12+v(.8),45),(cx+11+v(1.6)*1.3,51),(cx+15+v(2.4)*1.5,54)],turn=turn,**hk)

HEART=dict(T=["#.#","###",".#."],S=["##.##","#####","#####",".###.","..#.."],L=[".##.##.","#######","#######",".#####.","..###..","...#..."])
def heart(c,x,y,size,k='r'):
    P=HEART[size]; h,w=len(P),len(P[0]); m=Z()
    for j,r in enumerate(P):
        for i,ch in enumerate(r):
            X=int(round(x))-w//2+i; Y=int(round(y))-h//2+j
            if ch=='#' and 0<=X<N and 0<=Y<N: m[Y,X]=1
    c.part(m,k,'R' if k=='r' else 'h',-1,-1)
    if size=='L': c.px('w',[(-2,-2),(-2,-1)],round(x),round(y))
    if size=='S': c.px('w',[(-1,-1)],round(x),round(y))
def hearts(c,t,spec,rise=1.7):
    """spec: (x,y,start,size,color). Each pops in, floats up, shrinks away over 7 frames"""
    for x,y,t0,size,k in spec:
        a=t-t0
        if 0<=a<7:
            s='T' if a in(0,6) else 'S' if a in(1,5) else size
            heart(c,x+math.sin(a*1.1+x)*1.2,y-rise*a,s,k)
