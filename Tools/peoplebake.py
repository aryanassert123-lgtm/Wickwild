# Packs the KayKit adventurers (CC0): parts with up to two bones per corner, colours sorted by what they are, a coarse
# version of each part, and the pose of every bone in every frame of the chosen animations.
import json,struct,io,collections,math,glob
import numpy as np
from PIL import Image
A='D:/WickwildTest/Downloads/people/KayKit-Character-Pack-Adventures-1.0/addons/kaykit_character_pack_adventures/Characters/gltf/'
T={5126:('f',4),5123:('H',2),5121:('B',1),5125:('I',4)}; C={'SCALAR':1,'VEC2':2,'VEC3':3,'VEC4':4,'MAT4':16}
def load(f):
    b=open(f,'rb').read(); n=struct.unpack('<I',b[12:16])[0]; return json.loads(b[20:20+n]),b[28+n:]
def acc(j,b,i):
    a=j['accessors'][i]; v=j['bufferViews'][a['bufferView']]; t,s=T[a['componentType']]; n=C[a['type']]
    r=np.frombuffer(b,dtype='<'+t if s>1 else np.uint8,count=a['count']*n,offset=v.get('byteOffset',0)+a.get('byteOffset',0)).reshape(-1,n)
    return r
def quat(q):
    x,y,z,w=q/np.linalg.norm(q); return np.array([[1-2*(y*y+z*z),2*(x*y-z*w),2*(x*z+y*w)],[2*(x*y+z*w),1-2*(x*x+z*z),2*(y*z-x*w)],[2*(x*z-y*w),2*(y*z+x*w),1-2*(x*x+y*y)]])
def trs(t,r,s): m=np.eye(4); m[:3,:3]=quat(np.array(r,float))*np.array(s,float); m[:3,3]=t; return m
def local(n): return trs(n.get('translation',[0,0,0]),n.get('rotation',[0,0,0,1]),n.get('scale',[1,1,1]))
F=np.diag([-1.,1,1,1]) # to the left-handed world of Unity
BONES=23
# what a colour box means: 0 as it is, 1 skin, 2 hair, 3 clothes, 4 second cloth, 5 cape, 6 trousers and boots
KIND={'Barbarian':{(0,0):1,(1,0):2,(0,1):3,(1,1):3,(3,2):6},'Knight':{(0,0):1,(1,0):2,(0,1):5},'Mage':{(0,0):1,(7,2):1,(1,0):2,(0,1):3,(1,1):3,(5,0):4,(2,1):5,(7,1):6},'Rogue':{(0,0):1,(1,0):2,(0,1):3,(1,1):4,(3,2):6}}
KIND['Rogue_Hooded']=dict(KIND['Rogue'])
TAKE={'Barbarian':'ArmLeft ArmRight Body Head LegLeft LegRight Hat Cape 1H_Axe Mug Barbarian_Round_Shield','Knight':'ArmLeft ArmRight Body Head LegLeft LegRight Helmet Cape 1H_Sword Rectangle_Shield','Mage':'ArmLeft ArmRight Body Head LegLeft LegRight Hat Cape 2H_Staff Spellbook','Rogue':'ArmLeft ArmRight Body Head LegLeft LegRight Cape Knife 2H_Crossbow','Rogue_Hooded':'Head_Hooded'}
CLIPS='Idle Unarmed_Idle Walking_A Walking_C Running_A Sit_Floor_Idle Sit_Chair_Idle Lie_Idle Cheer Interact PickUp Use_Item 1H_Melee_Attack_Chop Hit_A Blocking 2H_Melee_Idle Throw Death_A'.split()
parts=collections.OrderedDict(); clips=[]; frames=[]
def coarse(V,I,cell):
    # corners in one small box become one
    key={};new=[];mp=[]
    for v in V:
        k=(tuple(np.floor(np.array(v[0])/cell).astype(int)),v[2],v[5],0 if v[5] else tuple(c//90 for c in v[6]))
        if k not in key: key[k]=len(new); new.append([np.array(v[0],float),np.array(v[1],float),v[2],v[3],v[4],v[5],1,np.array(v[6],float)])
        else:
            n=new[key[k]]; n[0]+=v[0]; n[1]+=v[1]; n[6]+=1; n[7]+=np.array(v[6],float)
        mp.append(key[k])
    out=[]
    for n in new:
        m=n[1]/(np.linalg.norm(n[1]) or 1); out.append((tuple(n[0]/n[6]),tuple(m),n[2],n[3],n[4],n[5],tuple((n[7]/n[6]).astype(int))))
    J=[];seen=set()
    for i in range(0,len(I),3):
        a,b,c=mp[I[i]],mp[I[i+1]],mp[I[i+2]]
        if a==b or b==c or a==c or (k:=tuple(sorted((a,b,c)))) in seen: continue
        seen.add(k); J+=[a,b,c]
    return out,J
TB='D:/WickwildTest/Downloads/people/tools/x/KayKit_RPGToolsBits_1.0_FREE/'
def tool(name,path,size,bone,m,bits=False):
    P=[];U=[];N=[];Fa=[]; d='D:/WickwildTest/Downloads/town/survival-kit/Models/OBJ format/'
    if bits: d=glob.glob(TB+'**/'+path+'.obj',recursive=True)[0].replace('\\','/').rsplit('/',1)[0]+'/'
    im=Image.open(TB+'Textures/tools_bits_texture.png' if bits else d+'Textures/colormap.png').convert('RGB'); W,H=im.size
    for l in open(d+path+'.obj'):
        q=l.split()
        if not q: continue
        if q[0]=='v': P.append(list(map(float,q[1:4])))
        elif q[0]=='vt': U.append(list(map(float,q[1:3])))
        elif q[0]=='vn': N.append(list(map(float,q[1:4])))
        elif q[0]=='f': Fa.append([tuple(int(x)-1 for x in a.split('/')) for a in q[1:]])
    V=[];I=[]
    for f in Fa:
        c=[]
        for a in f:
            p=m@np.array([*(np.array(P[a[0]])*size),1]); n=m[:3,:3]@np.array(N[a[2]]); u=U[a[1]]; col=im.getpixel((min(W-1,int(u[0]%1*W)),min(H-1,int((1-u[1]%1)*H))))
            V.append((tuple((F@p)[:3]),tuple(F[:3,:3]@n/np.linalg.norm(n)),bone,bone,255,0,col)); c.append(len(V)-1)
        for i in range(1,len(c)-1): I+=[c[0],c[i+1],c[i]]
    return V,I
for ch in TAKE:
    j,b=load(A+ch+'.glb'); nodes=j['nodes']; par={c:i for i,n in enumerate(nodes) for c in n.get('children',[])}; sk=j['skins'][0]; joints=sk['joints']; inv=acc(j,b,sk['inverseBindMatrices']).reshape(-1,4,4).transpose(0,2,1)
    im=j['images'][0]; v=j['bufferViews'][im['bufferView']]; I0=Image.open(io.BytesIO(b[v.get('byteOffset',0):v.get('byteOffset',0)+v['byteLength']])).convert('RGB'); W,H=I0.size
    for ni,n in enumerate(nodes):
        if 'mesh' not in n: continue
        short=n['name'].replace(ch+'_','') if ch!='Rogue_Hooded' else n['name'].replace('Rogue_','')
        if short not in TAKE[ch].split() and n['name'] not in TAKE[ch].split(): continue
        rigid=None
        if 'skin' not in n:
            m=local(n); k=par[ni]
            while k not in joints: m=local(nodes[k])@m; k=par[k]
            rigid=joints.index(k); m=np.linalg.inv(inv[rigid])@m
        V=[];I=[]
        for p in j['meshes'][n['mesh']]['primitives']:
            a=p['attributes']; P=acc(j,b,a['POSITION']).astype(float); N=acc(j,b,a['NORMAL']).astype(float); U=acc(j,b,a['TEXCOORD_0']); base=len(V)
            if rigid is None: J=acc(j,b,a['JOINTS_0']); Q=acc(j,b,a['WEIGHTS_0']).astype(float); Q=Q/Q.sum(1,keepdims=True)
            for i in range(len(P)):
                p3,n3=P[i],N[i]
                if rigid is not None: p3=(m@[*p3,1])[:3]; n3=m[:3,:3]@n3; n3=n3/np.linalg.norm(n3); b0=b1=rigid; w=1.
                else:
                    o=np.argsort(-Q[i]); b0,b1=int(J[i][o[0]]),int(J[i][o[1]]); w=Q[i][o[0]]/(Q[i][o[0]]+Q[i][o[1]]); b1=b1 if w<.995 else b0
                u=U[i]; box=(min(7,int(u[0]*8)),min(3,int(u[1]*4))); col=I0.getpixel((min(W-1,int(u[0]*W)),min(H-1,int(u[1]*H)))); kd=KIND[ch].get(box,0)
                if 'Cape' in n['name']: kd=5
                if kd:
                    mid=I0.getpixel((int((box[0]+.4)*W/8),int((box[1]+.45)*H/4))); lum=lambda q:.3*q[0]+.59*q[1]+.11*q[2]; s=int(max(60,min(255,150*(lum(col)+18)/(lum(mid)+18)))); col=(s,s,s)
                V.append((tuple((F@[*p3,1])[:3]),tuple(F[:3,:3]@n3),b0,b1,int(round(w*255)),kd,col))
            q=acc(j,b,p['indices']).ravel()
            for i in range(0,len(q),3): I+=[base+int(q[i]),base+int(q[i+2]),base+int(q[i+1])]
        name=(ch.split('_')[0]+' '+short) if short!=n['name'] else short
        parts[name]=(V,I)
    if ch=='Knight':
        an={a['name']:a for a in j['animations']}
        def world(M,i,memo):
            if i in memo: return memo[i]
            m=M[i] if i not in par else world(M,par[i],memo)@M[i]; memo[i]=m; return m
        for cn in CLIPS:
            a=an[cn]; tr=collections.defaultdict(dict); dur=0
            for c in a['channels']:
                s=a['samplers'][c['sampler']]; tr[c['target']['node']][c['target']['path']]=(acc(j,b,s['input']).ravel(),acc(j,b,s['output']).astype(float),s.get('interpolation','LINEAR')); dur=max(dur,j['accessors'][s['input']]['max'][0])
            cnt=max(1,int(round(dur*30))); clips.append((cn,len(frames),cnt)); feet=[]
            for f in range(cnt):
                t=dur*f/cnt; M=[]
                for i,n in enumerate(nodes):
                    q={'translation':n.get('translation',[0,0,0]),'rotation':n.get('rotation',[0,0,0,1]),'scale':n.get('scale',[1,1,1])}
                    for path,(ti,va,ip) in tr.get(i,{}).items():
                        k=int(np.clip(np.searchsorted(ti,t,'right')-1,0,len(ti)-1)); k2=min(k+1,len(ti)-1); u=0 if k2==k or ip=='STEP' else (t-ti[k])/(ti[k2]-ti[k]); x,y=va[k],va[k2]
                        if path=='rotation' and np.dot(x,y)<0: y=-y
                        q[path]=x*(1-u)+y*u
                    M.append(trs(q['translation'],q['rotation'],q['scale']))
                memo={}; row=[]
                for bi in range(BONES): row.append((F@world(M,joints[bi],memo)@inv[bi]@F)[:3])
                frames.append(np.array(row)); g=world(M,joints[17],memo); feet.append((g[2,3],g[1,3]))
            if 'Walk' in cn or 'Run' in cn:
                z=np.array(feet); print(cn,'stride speed %.2f'%(2*(z[:,0].max()-z[:,0].min())/dur))
        import types; src=open('New/swing2.py').read(); src=src[src.index('files={}'):src.index("if __name__")]; exec(src)
        names=[nodes[q]['name'] for q in joints[:BONES]]
        def record(ms,ix,p2):
            memo={}; frames.append(np.array([(F@world2(p2,ms,ix[nm],memo)@inv[bi]@F)[:3] for bi,nm in enumerate(names)]))
        world2=globals()['world'] if False else None
        exec("""def world2(par,M,i,memo):
    if i in memo: return memo[i]
    m=M[i] if i not in par else world2(par,M,par[i],memo)@M[i]; memo[i]=m; return m""",globals())
        world2=globals()['world2']
        def parts_of(m):
            R=m[:3,:3]; return m[:3,3],R
        def slerp(A_,B_,u):
            # between two turnings
            D=A_.T@B_; an_=math.acos(max(-1,min(1,(np.trace(D)-1)/2)))
            if an_<1e-4: return A_*(1-u)+B_*u
            ax=np.array([D[2,1]-D[1,2],D[0,2]-D[2,0],D[1,0]-D[0,1]])/(2*math.sin(an_)); t=an_*u; K_=np.array([[0,-ax[2],ax[1]],[ax[2],0,-ax[0]],[-ax[1],ax[0],0]]); return A_@(np.eye(3)+math.sin(t)*K_+(1-math.cos(t))*K_@K_)
        def mix(MA,MB,u):
            r=[]
            for p_,q_ in zip(MA,MB): m=np.eye(4); m[:3,:3]=slerp(p_[:3,:3],q_[:3,:3],u); m[:3,3]=p_[:3,3]*(1-u)+q_[:3,3]*u; r.append(m)
            return r
        def take(cn): return [M_ for _,_,M_ in poses(cn)]
        def at(L,t): i=int(math.floor(t)); return mix(L[i%len(L)],L[(i+1)%len(L)],t-i)
        def clip(cn,L,like):
            ix,p2=rig(files[like][0]); clips.append((cn,len(frames),len(L))); [record(M_,ix,p2) for M_ in L]
            return ix,p2
        for cn in 'Chopping Pickaxing Hammering Digging Sawing Working_B Ranged_2H_Aiming Ranged_2H_Shoot Waving'.split(): clip(cn,take(cn),cn)
        ch_=take('Chopping'); L=[mix(at(ch_,10.3),at(ch_,30),(i+1)/11*(i+1)/11*(3-2*(i+1)/11)) for i in range(10)]+[at(ch_,30+i) for i in range(16)]+[at(ch_,6+4.3*(i+1)/4) for i in range(4)]+[at(ch_,10.3+(.25 if i==0 else 0)) for i in range(6)]
        clip('Fell',L,'Chopping')
        hold=take('Holding_A'); hx,hp=rig(files['Holding_A'][0]); clip('Holding_A',hold,'Holding_A')
        ARMS=[n+q for n in ('upperarm','lowerarm','wrist','hand','handslot') for q in ('.l','.r')]
        wk=take('Walking_A'); wx,wp=rig(files['Walking_A'][0]); L=[]
        for M_ in wk:
            M_=list(M_)
            for n in ARMS: M_[wx[n]]=hold[0][hx[n]]
            L.append(M_)
        clip('Carry',L,'Walking_A')
        L=[]
        for i in range(48):
            u=0 if i<5 else min(1,(i-5)/12) if i<34 else max(0,1-(i-34)/11); u=u*u*(3-2*u); M_=[m.copy() for m in hold[0]]
            for n,deg in (('spine',26),('chest',30)):
                c,s_=math.cos(math.radians(deg*u)),math.sin(math.radians(deg*u)); X=np.eye(4); X[1:3,1:3]=[[c,-s_],[s_,c]]; M_[hx[n]]=M_[hx[n]]@X
            L.append(M_)
        clip('Pour',L,'Holding_A')
        hand=np.linalg.inv(inv[13]); print('hand slot',np.round(hand[:3,3],2)); left=np.linalg.inv(inv[8])
        half=np.diag([-1.,1,-1,1]); over=np.diag([-1.,-1,1,1])
        for nm,path,turn in [('Axe','axe',half),('Pickaxe','pickaxe',np.eye(4)),('Hammer','hammer',np.eye(4)),('Shovel','shovel',over),('Saw','saw',half),('Knife2','knife',half)]: parts[nm]=tool(nm,path,1.,13,hand@turn,True)
        def put(x,y,z,yaw=0): c,s_=math.cos(math.radians(yaw)),math.sin(math.radians(yaw)); m=np.eye(4); m[:3,:3]=[[c,0,s_],[0,1,0],[-s_,0,c]]; m[:3,3]=[x,y,z]; return m
        V1,I1=tool('Load Bucket','bucket_metal',.62,3,put(0,.66,.62),True); V2_,I2_=tool('Load Bucket','bucket_metal_handle',.62,3,put(0,.66,.62),True); parts['Load Bucket']=(V1+V2_,I1+[i+len(V1) for i in I2_])
        parts['Load Wood']=tool('Load Wood','resource-wood',4.6,3,put(0,.78,.60)); parts['Load Planks']=tool('Load Planks','resource-planks',1.9,3,put(0,.78,.60,90))
        parts['Load Stone']=tool('Load Stone','resource-stone',3.6,3,put(0,.76,.60)); VC=[];IC=[]
        def cube(x,y,z,a_,b_,c_,col):
            for ax in range(3):
                for sg in (-1,1):
                    n=[0,0,0]; n[ax]=sg; u=[0,0,0]; u[(ax+1)%3]=1; v=[0,0,0]; v[(ax+2)%3]=sg; k0=len(VC); h=np.array([a_,b_,c_])/2
                    for p,q in ((-1,-1),(1,-1),(1,1),(-1,1)): VC.append((tuple(np.array([x,y,z])+h*(np.array(n)+p*np.array(u)+q*np.array(v))),tuple(map(float,n)),3,3,255,0,col))
                    IC.extend([k0,k0+1,k0+2,k0,k0+2,k0+3])
        cube(0,.88,.62,.58,.38,.50,(186,122,78)); [cube(x,y,z,.2,.18,.19,(104,182,92)) for x,y,z in ((-.16,1.1,.73),(.15,1.12,.71),(-.02,1.11,.5),(.19,1.09,.5),(-.19,1.09,.5))]
        parts['Load Crops']=(VC,IC); parts['Load Meat']=tool('Load Meat','box',2.2,3,put(0,.72,.62))
# the same tools, carried on the back
kj,kb=load(A+'Knight.glb'); kn=kj['nodes']; ks=kj['skins'][0]; kinv=acc(kj,kb,ks['inverseBindMatrices']).reshape(-1,4,4).transpose(0,2,1); hand_=np.linalg.inv(kinv[13])
ang=math.radians(32); Rb=np.eye(4); Rb[:2,:2]=[[math.cos(ang),-math.sin(ang)],[math.sin(ang),math.cos(ang)]]; Rb[:3,3]=[.24,.74,-.42]
for nm in ('Axe','Pickaxe','Hammer','Shovel','Saw','2H_Crossbow'):
    key=nm if nm in parts else [q for q in parts if q.endswith(nm)][0]; V_,I_=parts[key]; m_=F@Rb@np.linalg.inv(hand_)@F
    parts['Back '+nm]=([(tuple((m_@[*v[0],1])[:3]),tuple(m_[:3,:3]@np.array(v[1])),3,3,255,v[5],v[6]) for v in V_],list(I_))
out=[]; tot=[0,0,0]
for name,(V,I) in parts.items():
    key={};V2=[];mp=[]; sm=collections.defaultdict(lambda:np.zeros(3))
    for v in V: sm[tuple(np.round(v[0],3))]+=np.array(v[1])
    for v in V:
        k=(tuple(np.round(v[0],4)),tuple(np.round(v[1],1)),v[2],v[3],v[4],v[5],v[6])
        if k not in key: key[k]=len(V2); V2.append(v)
        mp.append(key[k])
    I2=[mp[i] for i in I]; low,J=coarse(V2,I2,.15)
    b=struct.pack('<B',len(name))+name.encode()
    for vs,ix in ((V2,I2),(low,J)):
        b+=struct.pack('<ii',len(vs),len(ix))
        for v in vs:
            s=sm.get(tuple(np.round(v[0],3)),np.array(v[1])); L=np.linalg.norm(s); s=s/L if L>.5 else np.array(v[1]); by=lambda q:[int(np.clip(round(x*127),-127,127)) for x in q]
            b+=struct.pack('<fff4b4b4B4B',*v[0],*by(v[1]),0,*by(s),0,*v[6],v[5],v[2],v[3],v[4],0)
        b+=struct.pack('<%dH'%len(ix),*ix)
    out.append(b); tot[0]+=1; print(f'{name}: {len(I2)//3}->{len(J)//3}',end='; ')
pose=np.array(frames).astype('<f2') # frame, bone, 3 rows of 4
data=struct.pack('<iii',7422,len(out),BONES)+b''.join(out)+struct.pack('<ii',len(clips),len(frames))+b''.join(struct.pack('<B',len(n))+n.encode()+struct.pack('<ii',s,c) for n,s,c in clips)+pose.tobytes()
open('D:/WickwildTest/Assets/Wickwild/Resources/Town People.bytes','wb').write(data); print('\n',tot[0],'parts',len(clips),'clips',len(frames),'frames',len(data)//1024,'KB')
