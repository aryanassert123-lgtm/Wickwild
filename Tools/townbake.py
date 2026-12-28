# Packs the chosen pieces of the three Kenney sets (CC0) into one file: position, normal, corner direction, colour + what it is made of.
import struct,collections,math,sys
from PIL import Image
D='D:/WickwildTest/Downloads/town/'; K={'f':'fantasy-town-kit_2.0','c':'castle-kit','s':'survival-kit','t':'tools'}
USE={'f':'wall wall-doorway-square wall-doorway-round wall-window-shutters wall-window-glass wall-window-small wall-window-round wall-detail-cross wall-detail-diagonal wall-wood wall-wood-doorway-square wall-wood-window-shutters wall-wood-window-glass wall-wood-window-round wall-wood-detail-cross wall-wood-detail-diagonal roof roof-left roof-right roof-window roof-corner roof-high roof-high-left roof-high-right roof-high-window roof-high-corner chimney chimney-top planks planks-opening stairs-wide-wood stairs-wide-stone overhang lantern fence fence-gate hedge-large hedge stall stall-red stall-green stall-bench stall-stool cart cart-high fountain-round-detail fountain-square-detail banner-red banner-green windmill balcony-wall-fence tree tree-high-round pillar-wood',
'c':'wall wall-narrow-gate wall-corner metal-gate tower-square-base tower-square-mid tower-square-mid-door tower-square-mid-windows tower-square-top tower-square-top-roof tower-square-top-roof-high tower-square-top-roof-high-windows tower-slant-roof flag flag-banner-long flag-banner-short flag-pennant flag-wide siege-catapult siege-ballista',
's':'tent tent-canvas campfire-pit campfire-stand barrel barrel-open box box-large box-open chest bedroll bedroll-packed signpost workbench workbench-anvil workbench-grind resource-wood resource-planks resource-stone-large tree-log bucket resource-stone rock-a rock-b box-large-open grass-large grass campfire-fishing-stand structure-canvas','t':'anvil bucket_metal grindstone grindstone_wheel blueprint_stacked saw hammer axe pickaxe'}
# materials: 0 as it is, 1 red roof, 2 green roof, 3 blue roof, 4 stone wall, 5 castle stone, 6 timber, 7 dark timber, 8 plants, 9 water, 10 pale cloth
def kind(k,c):
    if k=='t': return 0
    r,g,b=c; m=max(c)-min(c)
    if m<26 and max(c)<130: return 0
    if r>190 and g<110 and b<125: return 1
    if k=='f' and g>150 and abs(g-b)<45 and r<120: return 2
    if b>r+45 and b>g+20: return 3 if b-r>60 else 4
    if g>r+30 and g>b+10: return 8
    if k=='c' and r>225 and g>150 and b>100 and r-b<135: return 5
    if r>200 and g>125 and b<140: return 6
    if r>90 and g<115 and b<95: return 7
    if m<62 and b>=r: return 4
    return 0
seen=collections.Counter(); out=[]; tv=tt=0
for k,l in USE.items():
    TB='D:/WickwildTest/Downloads/people/tools/x/KayKit_RPGToolsBits_1.0_FREE/'
    import glob
    d=glob.glob(TB+'**/anvil.obj',recursive=True)[0].replace('\\','/').rsplit('/',1)[0]+'/' if k=='t' else D+K[k]+'/Models/OBJ format/'; im=Image.open(TB+'Textures/tools_bits_texture.png' if k=='t' else d+'Textures/colormap.png').convert('RGB'); W,H=im.size
    for n in l.split():
        P=[];T=[];N=[];F=[]
        for line in open(d+n+'.obj'):
            q=line.split()
            if not q: continue
            if q[0]=='v': P.append(tuple(map(float,q[1:4])))
            elif q[0]=='vt': T.append(tuple(map(float,q[1:3])))
            elif q[0]=='vn': N.append(tuple(map(float,q[1:4])))
            elif q[0]=='f': F.append([tuple(int(x)-1 for x in a.split('/')) for a in q[1:]])
        idx={};V=[];I=[];sm=collections.defaultdict(lambda:[0,0,0])
        for f in F:
            c=[]
            for a in f:
                p=P[a[0]];m=N[a[2]];u=T[a[1]]; col=im.getpixel((min(W-1,int(u[0]%1*W)),min(H-1,int((1-u[1]%1)*H))))
                x,y,z=round(p[0],4),round(p[1],4),round(-p[2],4); nn=(m[0],m[1],-m[2]); s=sm[(round(x,3),round(y,3),round(z,3))]
                for i in range(3): s[i]+=nn[i]
                key=(x,y,z,round(nn[0],2),round(nn[1],2),round(nn[2],2),col)
                if key not in idx: idx[key]=len(V); V.append((x,y,z,nn,col,kind(k,col))); seen[(k,kind(k,col))]+=1
                c.append(idx[key])
            for i in range(1,len(c)-1): I+= [c[0],c[i+1],c[i]]
        name=k+'/'+n; b=struct.pack('<B',len(name))+name.encode()+struct.pack('<ii',len(V),len(I))
        sb=lambda q: int(max(-127,min(127,round(q*127))))
        for x,y,z,nn,col,kd in V:
            s=sm[(round(x,3),round(y,3),round(z,3))]; L=math.sqrt(sum(q*q for q in s)) or 1
            if L<0.5 or sum(s[i]/L*nn[i] for i in range(3))<0.12: s=nn; L=1 # a thin sheet: its two sides cancel each other out
            b+=struct.pack('<fff4b4b4B',x,y,z,sb(nn[0]),sb(nn[1]),sb(nn[2]),0,sb(s[0]/L),sb(s[1]/L),sb(s[2]/L),0,*col,kd)
        b+=struct.pack('<%dH'%len(I),*I); out.append(b); tv+=len(V); tt+=len(I)//3
open('D:/WickwildTest/Assets/Wickwild/Resources/Town Pieces.bytes','wb').write(struct.pack('<ii',7311,len(out))+b''.join(out))
print(len(out),'pieces',tv,'corners',tt,'triangles',sum(map(len,out))//1024,'KB'); print(sorted(seen.items()))
