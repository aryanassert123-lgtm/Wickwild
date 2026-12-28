from PIL import Image,ImageDraw,ImageFilter
import numpy as np,glob,math
C=128; A=Image.new('RGBA',(1024,1024),(0,0,0,0)); INK=(33,23,59)
def put(i,im): A.paste(im,(i%8*C,i//8*C))
fs=sorted(glob.glob('Temp2/icons/*.png'))
for i,f in enumerate(fs):
    a=np.asarray(Image.open(f).convert('RGBA')).astype(float)/255
    al=(a[...,3:]>0.02)|(a[...,:3].sum(2,keepdims=True)>0.02); a=np.concatenate([a[...,:3],al.astype(float)],2)
    im=Image.fromarray((a*255).astype('uint8'),'RGBA'); bb=im.getbbox()
    if not bb: print('empty',i); continue
    im=im.crop(bb); k=468/max(im.size); im=im.resize((int(im.width*k),int(im.height*k)),Image.LANCZOS); o=Image.new('RGBA',(512,512)); o.paste(im,((512-im.width)//2,(512-im.height)//2))
    # a clean dark edge that reads on any ground
    m=o.getchannel('A').filter(ImageFilter.MaxFilter(15)).filter(ImageFilter.GaussianBlur(2)); e=Image.new('RGBA',(512,512),INK+(0,)); e.putalpha(m); e.alpha_composite(o); put(i,e.resize((C,C),Image.LANCZOS))
S=512
def shape(draw,edge=26):
    m=Image.new('L',(S,S)); draw(ImageDraw.Draw(m)); return m,m.filter(ImageFilter.MaxFilter(edge|1)).filter(ImageFilter.GaussianBlur(1.5))
def grad(top,bot):
    y=np.linspace(0,1,S)[:,None,None]; c=np.array(top)*(1-y)+np.array(bot)*y; return Image.fromarray(np.broadcast_to(c,(S,S,3)).astype('uint8'),'RGB').convert('RGBA')
def icon(i,layers,edge=26):
    o=Image.new('RGBA',(S,S)); mm=None
    for d,t,b in layers:
        m,e=shape(d,edge); 
        if mm is None: k=Image.new('RGBA',(S,S),INK+(255,)); k.putalpha(e); o.alpha_composite(k); mm=1
        g=grad(t,b); g.putalpha(m); o.alpha_composite(g)
    put(i,o.resize((C,C),Image.LANCZOS))
def gust(d,off=0,w=44):
    # three curling lines of wind
    def line(p): 
        d.line(p,fill=255,width=w,joint='curve'); [d.ellipse([x-w/2,y-w/2,x+w/2,y+w/2],fill=255) for x,y in p]
    def curl(x,y,r,s): return [(x+r*math.sin(t),y-s*r*(1-0)+s*r*(1-math.cos(t)) if False else y-s*r+s*r*math.cos(t)) for t in np.linspace(0,math.radians(262),40)]
    line([(70,200+off)]+[(300,200+off)]+curl(300,200+off,62,1)); line([(40,285+off),(368,285+off)]+curl(368,285+off,58,1) if False else [(40,285+off),(378,285+off)]+curl(378,285+off,54,1)); line([(110,370+off),(270,370+off)]+curl(270,370+off,46,-1))
icon(40,[(lambda d:gust(d),(190,255,236),(60,196,184))])
def flame(d,k=1,dy=0):
    p=[(256,40),(300,130),(372,200),(410,300),(392,400),(330,462),(256,480),(182,462),(120,400),(104,310),(138,226),(182,250),(196,180),(228,112)]; c=(256,300)
    q=[(c[0]+(x-c[0])*k,c[1]+(y-c[1])*k+dy) for x,y in p]; r=[]
    n=len(q)
    for a in range(n):
        p0,p1,p2,p3=q[a-1],q[a],q[(a+1)%n],q[(a+2)%n]
        for t in np.linspace(0,1,12,endpoint=False): r.append(tuple(.5*(2*p1[j]+(p2[j]-p0[j])*t+(2*p0[j]-5*p1[j]+4*p2[j]-p3[j])*t*t+(3*p1[j]-p0[j]-3*p2[j]+p3[j])*t**3) for j in (0,1)))
    d.polygon(r,fill=255)
icon(41,[(flame,(255,150,70),(236,60,66)),(lambda d:flame(d,.6,58),(255,228,130),(255,170,70))])
# three attacks
def swing(d): d.arc([60,70,470,480],150,330,fill=255,width=62); d.polygon([(470,250),(430,330),(380,236)],fill=255); d.rounded_rectangle([210,250,300,370],22,fill=255); d.line([(255,190),(255,260)],fill=255,width=22)
icon(42,[(swing,(255,224,140),(255,140,70))])
def fox(d): d.polygon([(70,60),(196,150),(316,150),(442,60),(452,250),(400,340),(300,440),(256,470),(212,440),(112,340),(60,250)],fill=255)
def cheeks(d): d.polygon([(66,250),(170,300),(256,455),(342,300),(446,250),(400,340),(300,440),(256,470),(212,440),(112,340)],fill=255)
def ears(d): d.polygon([(100,110),(178,166),(112,220)],fill=255); d.polygon([(412,110),(334,166),(400,220)],fill=255)
def face(d): d.polygon([(150,238),(208,262),(196,290),(158,276)],fill=255); d.polygon([(362,238),(304,262),(316,290),(354,276)],fill=255); d.ellipse([228,412,284,456],fill=255)
icon(43,[(fox,(255,196,84),(244,92,44)),(cheeks,(255,248,214),(255,228,160)),(ears,(150,30,40),(120,20,40)),(face,(33,14,30),(33,14,30))])
def bird(d): d.polygon([(256,470),(206,330),(150,300),(20,60),(120,110),(150,60),(212,150),(232,90),(256,60),(280,90),(300,150),(362,60),(392,110),(492,60),(362,300),(306,330)],fill=255)
def core(d): d.polygon([(256,450),(224,320),(230,200),(256,120),(282,200),(288,320)],fill=255)
def beak(d): d.polygon([(256,480),(234,404),(278,404)],fill=255)
icon(44,[(bird,(255,206,92),(244,84,44)),(core,(255,248,214),(255,220,140)),(beak,(70,24,40),(33,14,30))])
A.paste(Image.new('RGBA',(C,C),(255,255,255,255)),(0,7*C)); A.save('Assets/Wickwild/Resources/Wick Icons.png')
bg=Image.new('RGBA',(1024,768),(62,44,90,255)); bg.alpha_composite(A.crop((0,0,1024,768))); bg.save('Shots/icons.png')
