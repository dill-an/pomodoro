from rig import *
A={}
def add(name,frames,ms,loop=True,loopFrom=0,move=(0,0),next=None,edge='floor',note=''):
    if isinstance(ms,int): ms=[ms]*len(frames)
    assert len(ms)==len(frames)
    A[name]=dict(frames=[f.im for f in frames],ms=ms,loop=loop,loopFrom=loopFrom,move=move,next=next,edge=edge,note=note)
def F(fn,*a,**k): c=Cv(); fn(c,*a,**k); return c
# idle
add('idle',[F(sit,tl=tsway(k),drop=d,eyes=e,ears=r) for k,d,e,r in[(0,0,'open',('up','up')),(1,0,'open',('up','up')),(2,1,'open',('up','up')),(1,1,'half',('up','up')),(0,1,'closed',('up','up')),(-1,0,'open',('up','up')),(-2,0,'open',('perk','up')),(-1,0,'open',('up','up'))]],[260,200,260,70,110,200,200,200],note='Sits, blinks, flicks tail')
add('walk',[F(walkpose,f,bob=[0,1,1,0][f%4],hb=[0,0,1,1][f%4]) for f in range(8)],100,move=(2,0),note='Faces right. Flip for left')
# hover on floor
UU=('up','up')
hv=[F(sit,ears=UU,turn=2),F(sit,ears=('perk','up'),mouth='cat',drop=-1),F(sit,ears=('bend','up'),mouth='smile'),F(sit,ears=('curl','up'),mouth='smile',tl=tsway(1))]
hv+=[F(sit,ears=('curl','up'),mouth='smile',eyes=e,tl=tsway(k),drop=d) for e,k,d in[('open',2,0),('happy',1,1),('happy',0,1),('happy',-1,1),('open',-2,0),('open',-1,0)]]
hv+=[F(sit,ears=('bend','up'),mouth='smile',tl=tsway(0)),F(sit,ears=('curl','up'),mouth='smile',tl=tsway(1))]
def with_hearts(fr,ms,loopFrom,spec,pose,hold=10):
    """intro frames, then `hold` smiling frames with hearts, then the original loop"""
    mid=[]
    for t in range(hold):
        c=pose(t); hearts(c,t,spec); mid.append(c)
    return fr[:2]+mid+fr[loopFrom:],ms[:2]+[105]*hold+ms[loopFrom:],2+hold
def beat(t): # ear folds, then happy eyes, then back to looking at you
    return dict(ears=('bend' if t==0 else 'curl','up'),mouth='smile',eyes='happy' if 2<=t<=7 else 'open')
hv,hms,hl=with_hearts(hv,[80,120,90,200,220,160,220,220,260,220,90,220],3,
  [(31,18,0,'L','r'),(15,21,1,'S','p'),(47,20,3,'L','p')],
  lambda t:F(sit,tl=tsway([0,1,2,2,1,0,-1,-2,-1,0][t]),drop=1 if t in(2,3,6,7) else 0,**beat(t)))
add('hover',hv,hms,loopFrom=hl,note='Stops, looks at you, curls one ear, smiles. Hearts pop up once at the start')
# climb
add('climb',[F(climbpose,f,sway=[0,0,1,1][f%4],hy=[0,-1,-1,0][f%4]) for f in range(8)],110,move=(0,-2),edge='wall',note='Right wall. Flip for left wall')
hc=[('up','cat','open',2),('bend','smile','open',0),('curl','smile','open',0),('curl','smile','happy',0),('curl','smile','happy',0),('curl','smile','open',0),('bend','smile','open',0),('curl','smile','open',0)]
def tc(k): return [(40,57),(34,58),(29,55),(25+k,50),(20+k,51-k)]
cf=[F(climbpose,0,turn=t,ears=(e,'up'),mouth=m,eyes=y,tl=tc([0,1,2,1,0,-1,-2,-1][i])) for i,(e,m,y,t) in enumerate(hc)]
cf,cms,cl=with_hearts(cf,[80,90,260,200,240,280,90,240],2,
  [(41,14,0,'L','r'),(23,20,1,'L','p'),(56,16,3,'S','r')],
  lambda t:F(climbpose,0,turn=0,tl=tc([0,1,2,2,1,0,-1,-2,-1,0][t]),**beat(t)))
add('hover_climb',cf,cms,loopFrom=cl,edge='wall',note='Hover reaction while on the wall, with hearts')
# hang
add('hang',[F(hangpose,f,hy=[0,1,1,0][f%4]) for f in range(8)],120,move=(2,0),edge='ceiling',note='Paw over paw. Faces right. Flip for left')
gf=[F(hangpose,None,turn=t,ears=(e,'up'),mouth=m,eyes=y,lag=[0,1,2,1,0,-1,-2,-1][i]) for i,(e,m,y,t) in enumerate(hc)]
gf,gms,gl=with_hearts(gf,[80,90,220,200,220,240,90,220],2,
  [(10,37,0,'L','r'),(56,35,1,'L','p'),(16,45,2,'S','p'),(55,46,3,'S','r')],
  lambda t:F(hangpose,None,turn=0,lag=[0,1,2,2,1,0,-1,-2,-1,0][t],**beat(t)))
add('hover_hang',gf,gms,loopFrom=gl,edge='ceiling',note='Hover reaction while hanging, with hearts at his sides')
# transitions
Wx=60.3
add('floor_to_wall',[F(walkpose,None),F(walkpose,None,crouch=3),
 F(climbpose,None,dy=1,front=[(Wx,46),(Wx,41)],hind=[(53,60.4),(46,60.4)],hx=-2,hy=4),
 F(climbpose,None,front=[(Wx,41),(Wx,35)],hind=[(55,60.4),(48,60.4)]),
 F(climbpose,None,front=[(Wx,40),(Wx,33)],hind=[(Wx,56),(50,60.4)]),F(climbpose,0)],[80,120,90,90,90,90],loop=False,next='climb',edge='floor+wall',note='Cell sits in the bottom right corner')
add('wall_to_ceiling',[F(climbpose,0),
 F(climbpose,None,dy=-7,front=[(Wx,34),(Wx,27)],hind=[(Wx,48),(Wx,53)]),
 F(climbpose,None,dy=-13,front=[(Wx,27),(56,2.4)],hind=[(Wx,42),(Wx,47)],turn=2),
 F(hangpose,None,turn=0,lag=6,cx=37,arms=[(21,2.4),(53,2.4)]),F(hangpose,None,turn=-3,lag=-3,cx=34,arms=[(17,2.4),(50,2.4)]),F(hangpose,0,turn=-3)],[90,110,110,110,110,90],loop=False,next='hang (flipped)',edge='wall+ceiling',note='Cell sits in the top right corner')
fl=[F(front,32,-4+0,[(13,24+j),(50,26-j)],[(23-j,58),(41+j,57)],[(36,51),(43,49),(46,42),(44+3*j,36)],eyes='wide',mouth='o',ears=('perk','perk')) for j in(0,1)]
add('fall',fl,90,edge='air',note='Loop while dropping; app moves the window down')
add('land',[F(sit,drop=5,eyes='closed',ears=('droop','droop'),tl=[(31,41),(37,41),(42,40),(46,38)]),F(sit,drop=3,eyes='closed',ears=('droop','droop')),F(sit,drop=-1,eyes='wide',ears=('perk','perk')),F(sit)],[110,90,110,120],loop=False,next='idle',note='Squash and recover')
# angry
def mark(c,big):
    x,y=50,22
    P=[(0,2),(1,2),(2,1),(2,0),(4,0),(4,1),(5,2),(6,2),(0,4),(1,4),(2,5),(2,6),(4,6),(4,5),(5,4),(6,4)]
    c.px('r',P,x,y-(1 if big else 0))
    if big: c.px('R',[(2,1),(4,1),(2,5),(4,5)],x,y-1)
def lash(k): return [(31,41),(36,40),(40+k*.5,35),(41+k*1.6,29),(42+k*3,24)]
an=[F(sit,eyes='open',mouth='frown',ears=('droop','droop')),F(sit,drop=1,eyes='angry',mouth='frown',ears=('back','back'),tailpuff=1)]
for i,(k,hx,m) in enumerate([(-2,0,'frown'),(0,0,'frown'),(2,0,'frown'),(1,-1,'hiss'),(-1,1,'hiss'),(-2,-1,'hiss'),(0,1,'hiss'),(2,0,'frown')]):
    c=F(sit,eyes='angry',mouth=m,ears=('back','back'),puff=True,tailpuff=1.9,tl=lash(k),hx=hx,drop=0 if m=='hiss' else 1); mark(c,i%2); an.append(c)
add('angry',an,[90,90,120,120,120,90,90,90,90,120],loopFrom=2,note='Ears back, puffed up, hisses')
# sleep
def loaf(c,br=0,zs=(),eyes='closed',hy=0):
    b=ell(35,54,22,9.4+br,2.5)&(YY<=62)
    c.part(b)
    for x in(40,45,50): c.px('d',[(x+i//3,45-br+i) for i in range(1,6)]+[(x+1+i//3,45-br+i) for i in range(1,6)],0,0,b)
    tail(c,[(54,57),(50,60.6),(43,60.6),(37,60.2)],1.8)
    m=ell(15,60.4,4.5,2.3,2.6)|ell(27,60.4,4.5,2.3,2.6); 
    head(c,-2,32+hy,eyes,'cat',ears=('droop','up'),collar=False)
    for x in(16,27): c.part(ell(x,60.6,3.6,2,2.6),'w','s',0,-1)
    for x,y,s in zs:
        P=[(i,0) for i in range(s)]+[(i,s-1) for i in range(s)]+[(s-1-i,i) for i in range(s)]
        c.px('z',P,x,y)
Zs=[[],[(33,34,3)],[(34,32,3)],[(36,29,4)],[(37,26,4),(33,34,3)],[(39,22,5),(34,32,3)],[(40,18,5),(36,29,4)],[(37,26,4)]]
sl=[F(sit,eyes='half'),F(sit,drop=2,eyes='half',ears=('droop','up')),F(sit,drop=5,eyes='closed',ears=('droop','droop'))]+[F(loaf,[0,0,1,1,1,1,0,0][i],Zs[i],hy=[0,0,0,-1,-1,0,0,0][i]) for i in range(8)]
add('sleep',sl,[300,300,200]+[320]*8,loopFrom=3,note='Break time. Nods off, then breathes with Zs')
# celebrate
rng=np.random.RandomState(5); con=[(rng.uniform(-3.4,3.4),rng.uniform(-6.5,-2.5),'ryugp'[i%5]) for i in range(20)]
def confetti(c,t):
    for i,(vx,vy,k) in enumerate(con):
        x=32+vx*t*1.5+(6 if vx>0 else -6); y=30+vy*t+.55*t*t
        c.px(k,[(0,0),(1,0)] if (i+t)%2 else [(0,0),(0,1)],int(x),int(y))
def jump(h,wave=0,**k):
    c=Cv(); confetti(c,k.pop('t')); hop=h>0
    front(c,32,-h,[(13,28-h+2*wave),(50,28-h-2*wave)],[(25,59-h),(38,59-h)] if hop else None,[(36,56-h),(43,56-h),(47,50-h),(45,45-h)],eyes='happy',mouth='smile',**k); return c
ce=[F(sit,drop=4,eyes='closed',mouth='smile')]+[jump(h,w,t=t) for t,(h,w) in enumerate([(6,0),(11,1),(12,-1),(7,1)],1)]
def cs(t,d,**k): c=Cv(); confetti(c,t); sit(c,drop=d,**k); return c
ce+=[cs(5,4,eyes='happy',mouth='smile')]+[jump(h,w,t=t) for t,(h,w) in enumerate([(6,0),(11,-1),(12,1),(7,0)],6)]
ce+=[cs(10,3,eyes='happy',mouth='smile'),cs(11,0,eyes='happy',mouth='smile'),F(sit,mouth='smile',tl=tsway(1))]
add('celebrate',ce,[120,80,90,110,80,110,80,90,110,80,110,220,350],loop=False,next='idle',note='Session finished. Two hops with confetti')

if __name__=='__main__':
    import os,shutil
    out='cat_sprites_build'; shutil.rmtree(out,ignore_errors=True)
    for d in('strips','previews'): os.makedirs(f'{out}/{d}')
    cols=max(len(a['frames']) for a in A.values()); sheet=np.zeros((N*len(A),N*cols,4),np.uint8)
    J=dict(image='cat_sheet.png',image2x='cat_sheet_2x.png',cell=[N,N],columns=cols,rows=len(A),
      notes=['Native art faces right / uses the right wall. Mirror horizontally for left.',
             'Cells are flush with their edge: cell bottom = floor, cell right = wall, cell top = ceiling.',
             'loopFrom: play frames 0..loopFrom-1 once, then loop from loopFrom to the end.',
             'movePerFrame is in 1x sprite pixels; multiply by display scale. It matches the paws, so they do not slide.'],animations={})
    for r,(n,a) in enumerate(A.items()):
        s=np.concatenate(a['frames'],1); sheet[r*N:(r+1)*N,:s.shape[1]]=s
        Image.fromarray(s).save(f'{out}/strips/{n}.png')
        J['animations'][n]=dict(row=r,frames=len(a['frames']),durationsMs=a['ms'],loop=a['loop'],loopFrom=a['loopFrom'],movePerFrame=list(a['move']),next=a['next'],edge=a['edge'],note=a['note'])
        g=[]
        for f in a['frames']:
            i=Image.new('RGBA',(N,N),'#a9d3dd'); i.alpha_composite(Image.fromarray(f)); g.append(i.convert('RGB').resize((256,256),0))
        # shared palette
        g=[i.quantize(64,dither=0) for i in g]
        g[0].save(f'{out}/previews/{n}.gif',save_all=True,append_images=g[1:],duration=a['ms'],loop=0,disposal=1)
    S=Image.fromarray(sheet); S.save(f'{out}/cat_sheet.png'); S.resize((S.width*2,S.height*2),0).save(f'{out}/cat_sheet_2x.png')
    json.dump(J,open(f'{out}/cat_sheet.json','w'),indent=1)
    # review images
    names=list(A)
    for p in range(0,len(names),3):
        sub=names[p:p+3]; k=3; im=Image.new('RGBA',(8*N*k,0+len(sub)*2*N*k),'#a9d3dd'); y=0
        d=ImageDraw.Draw(im)
        for n in sub:
            for i,f in enumerate(A[n]['frames']):
                im.alpha_composite(Image.fromarray(f).resize((N*k,)*2,0),((i%8)*N*k,y+(i//8)*N*k)); d.rectangle(((i%8)*N*k,y+(i//8)*N*k,(i%8+1)*N*k-1,y+(i//8+1)*N*k-1),outline='#7fb3bd')
            d.text((4,y+4),n,fill='black'); y+=N*k*(1+(len(A[n]['frames'])>8))
        im.crop((0,0,im.width,y)).convert('RGB').save(f'rev{p//3}.png')
    os.makedirs(f'{out}/source')
    for fn in('rig.py','build.py'):
        t=open(fn).read().replace("out='/home/claude/out/cat"+"_sprites'; shutil.rmtree(out,ignore_errors=True)","out='cat_sprites_build'; shutil.rmtree(out,ignore_errors=True)").replace('/home/claude/'+'rev','rev')
        open(f'{out}/source/{fn}','w').write(t)
    print({n:len(a['frames']) for n,a in A.items()})
