"""Draws the nine puzzle stone signs (original art; fire reuses the element sign) as StoneSigns0..2.png and UiIcons/stone_*.png.
Writes a new guid into each .meta, so keep the old .meta files when only the drawing changes.
Run: python Tools~/make_stone_signs.py Assets/Resources <preview.png>   (from unity/DominoRushTumble)
"""
import sys,uuid,math
import numpy as np
from PIL import Image,ImageDraw
from scipy.ndimage import distance_transform_edt as edt
R=sys.argv[1]; K=4; N=256; W=23
def new():
    im=Image.new('L',(N*K,N*K));return im,ImageDraw.Draw(im)
def line(d,p,w=W,close=False,c=255):
    p=[(x*K,y*K) for x,y in p]
    if close:p=p+[p[0]]
    d.line(p,fill=c,width=int(w*K))
    for x,y in p:d.ellipse([x-w*K/2,y-w*K/2,x+w*K/2,y+w*K/2],fill=c)
def circ(d,x,y,r,w=W):
    line(d,[(x+r*math.cos(a/90*math.pi),y+r*math.sin(a/90*math.pi)) for a in range(181)],w)
def dot(d,x,y,r,c=255): d.ellipse([(x-r)*K,(y-r)*K,(x+r)*K,(y+r)*K],fill=c)
def bez(a,b,c,e,n=40): return [tuple((1-t)**3*a[i]+3*(1-t)**2*t*b[i]+3*(1-t)*t*t*c[i]+t**3*e[i] for i in(0,1)) for t in [k/n for k in range(n+1)]]
s={}
def sign(n):
    def deco(f):
        im,d=new();f(d);s[n]=im.resize((N,N),Image.LANCZOS)
    return deco
@sign('gold')
def _(d): circ(d,128,128,88); dot(d,128,98,17); dot(d,128,158,17)
@sign('gem')
def _(d):
    line(d,[(78,54),(178,54),(220,104),(128,212),(36,104)],close=True); line(d,[(36,104),(220,104)],17)
@sign('wild')   # a four-pointed spark bridging two dots
def _(d):
    p=[]
    for k in range(4):
        a=k*math.pi/2-math.pi/2;b=a+math.pi/2
        p+=bez((128+96*math.cos(a),128+96*math.sin(a)),(128+34*math.cos(a),128+34*math.sin(a)),(128+34*math.cos(b),128+34*math.sin(b)),(128+96*math.cos(b),128+96*math.sin(b)))
    line(d,p); dot(d,128,128,15)
@sign('chain')
def _(d):
    for x,y in((92,164),(164,92)):
        q=[]
        for a in range(0,361,6):
            t=math.radians(a);u=(34 if math.cos(t)>=0 else -34)+32*math.cos(t);v=32*math.sin(t)
            q.append((x+(u+v)*.7071,y+(-u+v)*.7071))
        line(d,q,21)
@sign('key')
def _(d): circ(d,128,82,42); line(d,[(128,124),(128,218)]); line(d,[(128,214),(170,214)]); line(d,[(128,174),(160,174)])
@sign('shield')
def _(d):
    q=[(128,38),(210,66)]+bez((210,66),(214,150),(180,196),(128,220))+bez((128,220),(76,196),(42,150),(46,66)); line(d,q,close=True); line(d,[(128,92),(128,160)],19);line(d,[(94,126),(162,126)],19)
@sign('heavy')
def _(d): line(d,[(82,104),(174,104),(212,212),(44,212)],close=True); circ(d,128,70,30)
@sign('bouncer') # an arrow that turns off to the side
def _(d): line(d,[(70,218)]+bez((70,218),(70,130),(100,96),(196,96))); line(d,[(146,42),(202,96),(146,150)])
@sign('mystery')
def _(d): line(d,bez((76,94),(76,22),(184,22),(184,94))+bez((184,94),(184,136),(128,134),(128,172)),26); dot(d,128,218,17)
s['fire']=Image.open(R+'/UiIcons/sign_fire.png').convert('RGBA').split()[3]
meta=open(R+'/UiIcons/sign_fire.png.meta',encoding='utf-8',newline='').read(); dmeta=open(R+'/ElementSigns.png.meta',encoding='utf-8',newline='').read()
import re
def wm(p,m):
    g=uuid.uuid5(uuid.NAMESPACE_URL,'domino-rush/'+p.split('/')[-1]).hex
    open(p+'.meta','w',encoding='utf-8',newline='').write(re.sub(r'guid: \w+','guid: '+g,m,count=1))
for n,a in s.items():
    if n=='fire':continue
    o=Image.new('RGBA',(N,N),(255,255,255,0));o.putalpha(a);p=f'{R}/UiIcons/stone_{n}.png';o.save(p,optimize=True);wm(p,meta)
def field(a):
    b=np.asarray(a)>127;dist=edt(b)-edt(~b);dist-=np.sign(dist)*.5
    return Image.fromarray(np.clip((.5+dist/48)*255,0,255).astype('uint8'))
order=['gold','gem','wild','fire','chain','key','shield','heavy','bouncer','mystery']
e=Image.new('L',(N,N),0)
for i in range(3):
    c=[field(s[n]) for n in order[i*4:i*4+4]]
    while len(c)<4:c.append(e)
    p=f'{R}/StoneSigns{i}.png';Image.merge('RGBA',c).save(p,optimize=True);wm(p,dmeta)
o=Image.new('RGB',(1320,140),(246,240,224))
for i,n in enumerate(order): o.paste((40,60,140),(i*132,4),s[n].resize((128,128)))
o.save(sys.argv[2])
