"""Game hair and facial hair for the Salou roster.
Run in Blender 5.2 in background from the project root. Coordinate system in
millimetres relative to the midpoint of the eyes. Negative Y faces forward.
The generated files are baked by the Unity menu Orcos 4 / Dress the five heroes.
"""
import argparse
import json
from pathlib import Path
import math
from math import sin, cos, pi, sqrt, asin, atan2
import random
import struct
import sys
import bpy
import bmesh
from mathutils import Vector

HEROES = ('JavierCallejo','DavidFlores','NachoDelPaso','MihailYavorov','Vadillo')
# Opaque clumps avoid sorting artifacts and the overdraw of nested alpha cards.
SWATCHES = ((41,29,25),(48,31,24),(82,50,37),(99,64,43),(58,38,27))

def mix(a,b,t):
    return a+(b-a)*t

def envelope(t):
    return max(0, sin(t*pi))**.61

def smooth(a,b,v):
    t = min(1,max(0,(v-a)/(b-a)))
    return t*t*(3-2*t)

class Groom:
    def __init__(self, number, variation=0):
        self.id=number
        self.rng=random.Random(3109+87*number+variation*331)
        self.pts=[]
        self.tri=[]
        self.attrs=[]
        self.parts=[]
        self.radius=[84,86,88,87,88][self.id]
        self.top=[134,126,132,130,137][self.id]

    def vertex(self,co,uv,col,kind):
        self.pts.append(Vector(co)*.001)
        self.attrs.append((uv,[min(255,max(0,int(k))) for k in col],kind))
        return len(self.pts)-1

    def tube(self,rings,closed=False):
        this=len(self.parts)
        self.parts.extend([this]*sum(map(len,rings)))
        n = len(rings[0])
        for j in range(len(rings) if closed else len(rings)-1):
            a,b=rings[j],rings[(j+1)%len(rings)]
            for k in range(n):
                q=(k+1)%n
                self.tri.extend(((a[k],a[q],b[k]),(b[k],a[q],b[q])))
        if not closed:
            for a in (rings[0][::-1],rings[-1]):
                for k in range(1,n-1):self.tri.append((a[0],a[k],a[k+1]))

    def tint(self,scale):
        return [v*scale for v in SWATCHES[self.id]]

    def scalp(self,a,t):
        c,s=cos(a),sin(a)
        # Recessed temples, slightly uneven hairlines and a tapered nape.
        front=smooth(.04,.77,c)
        nape=smooth(.08,.70,-c)
        line=mix(14,[49,52,49,51,55][self.id],front)-nape*(76 if self.id!=4 else 106)
        line+=5*sin(3*a+self.id)+2*sin(12*a)+.9*cos(25*a)
        line-=11*math.exp(-((abs(atan2(s,c))-1.34)/.147)**2)
        b=mix(asin(line/self.top),1.534,t)
        w=self.radius+1.05*sin(14*a+1.8*t)+.85*sin(22*a+t)
        return Vector((w*s*cos(b),4-(112 if c<0 else 96)*c*cos(b),self.top*sin(b)))

    def cap(self):
        rings=[]
        for j in range(13):
            t=max(0,(j-1)/11)
            ring=[]
            for i in range(52):
                a=2*pi*i/52
                p=self.scalp(a,t)
                if j==0:
                    p.x*=.79;p.y*=.79;p.z-=2
                shade=(.95+.22*t+.042*cos(17*a+2*t)+.04*sin(34*a))*(.74 if j==0 else 1)
                ring.append(self.vertex(p,(i/52,t),self.tint(shade),1))
            rings.append(ring)
        self.tube(rings)

    def lock(self,path,width,depth=None,*,hint=(0,0,1),shade=1,steps=6,sides=6,kind=1,uniform=False,closed=False):
        depth=depth or width*.67
        path=[Vector(v) for v in path]
        rings=[]
        for j in range(steps if closed else steps+1):
            t=j/steps
            if len(path)==4 and not closed:
                a,b,c,d=path
                u=1-t
                point=a*u**3 + b*3*t*u*u + c*3*t*t*u + d*t**3
                tangent=((b-a)*u*u+(c-b)*2*u*t+(d-c)*t*t).normalized()
            else:
                point=path[j]
                q=(j+1)%len(path) if closed else min(j+1,len(path)-1)
                tangent=(path[q]-path[j-1 if closed or j>0 else 0]).normalized()
            if j==0 or closed:
                right=tangent.cross(Vector(hint)).normalized()
                if right.length<.05: right=tangent.cross(Vector((1,0,0))).normalized()
            else:
                right=right-(right.dot(tangent))*tangent
                right.normalize()
            up=right.cross(tangent).normalized()
            fade=1 if uniform else .085+.84*envelope(t)+.41*(1-t)**3
            root=mix(.64,1.14,smooth(0,.68,t))
            ring=[]
            for i in range(sides):
                a=2*pi*i/sides
                q=point+fade*(right*width*cos(a)+up*depth*sin(a))
                col=self.tint(shade*root*(.92+.19*sin(a)+.045*cos(3*a)))
                if kind==3: col=(44,29,22)
                if kind==4: col=[v*shade*root for v in (76,51,39)]
                if kind==5: col=(207,160,91)
                ring.append(self.vertex(q,(i/sides,t),col,kind))
            rings.append(ring)
        self.tube(rings,closed)

    def short(self):
        rng=self.rng
        n=self.id
        # The short back and sides lie against the scalp, but break up its
        # outline at the nape. Each row staggers the parting between clumps.
        for j in range(2 if n!=1 else 1):
            for i in range(24):
                a=1.04+4.16*(i+rng.random()*.5)/23
                root=self.scalp(a,.51+.24*j)
                mid=self.scalp(a+.075,.34+.21*j)
                end=self.scalp(a+.12,rng.uniform(0,.044)+.26*j)
                lift=Vector((sin(a),-cos(a),.12))
                root-=lift*8
                self.lock([root,mid+lift*6,mid.lerp(end,.76)+lift*3,end-lift*2],
                    rng.uniform(9,15),rng.uniform(3.1,5.1),hint=lift,shade=rng.uniform(.85,1.22),steps=5)
        # Fine locks form a continuous sweep over the crown and into the fade.
        # Rooted guides follow the ellipsoid to avoid a band between hair zones.
        for i in range(24):
            a=1.16+4.0*(i+rng.random()*.56)/23
            flow=.11 if n==0 else .19 if n==1 else -.205 if n==2 else .26
            q=self.scalp(a,.95)
            m=self.scalp(a+flow*.28,.79)
            u=self.scalp(a+flow*.59,.48)
            t=self.scalp(a+flow,rng.uniform(.09,.34))
            v=Vector((sin(a),-cos(a),.25))
            length=5 if n==1 else rng.uniform(8,15)
            self.lock([q-Vector((0,0,9)),m+v*length+Vector((0,0,9)),u+v*length,t-v*1.6],
                        rng.uniform(9,14),rng.uniform(4.0,6.5),hint=v,shade=rng.uniform(.84,1.10),steps=7)
        for side in (-1,1):
            for i in range(5):
                x=side*(78 if n==0 else 80)
                down=rng.uniform(-21,-10)+i*2
                self.lock([(x*.89,-24+2.4*i,49),(x+side*7,-31+i*3.1,34),
                           (x+side*.7,-23+2.3*i,4),(x*.928,-20+i*2.7,down)],6,4,
                           hint=(side,0,0),shade=rng.uniform(.75,.99),steps=6)
        # Arc the top locks from their roots to individual tips rather than
        # building a regular fringe. Style is driven by each hero's references.
        for j in range(34):
            x=rng.uniform(-65,65)
            y=rng.uniform(-51,50)
            f=sqrt(max(.18,1-(x/94)**2-((y-5)/115)**2))
            h=self.top*f
            shade=rng.uniform(.78,1.21)
            if n==1:
                self.lock([(x*.92,y,h-12),(x+3,y-3,h+14),(x-7,y+16,h+9),(x*.95-9,y+29,h-13)],
                            11,6,shade=shade,steps=4)
            else:
                lift=rng.uniform(14,32) if n==0 else rng.uniform(8,24)
                drift=rng.uniform(-15,15) if n==0 else (-32 if n==2 else 29)
                self.lock([(x*.93,y,h-14),(x*.94-drift*.13,y-14,h+lift),
                           (x*.9+drift*.51,y+19,h+lift-3),(x*.68+drift,y+34,h-29)],
                           rng.uniform(12,21),rng.uniform(7,12),shade=shade,steps=7)
        if n==1:
            for i in range(17):
                x=(i-8)*7.4
                f=sqrt(1-(x/86)**2)
                y=5-80*f+2*sin(1.47*i)
                z=53*f+rng.uniform(-4,5)
                self.lock([(x,y+9,z-2),(x+rng.uniform(0,7),y-6,z+23),(x-11,y+25,z+55),
                           (x*.69-16,y+65,z+42)],rng.uniform(6,11),5,shade=rng.uniform(.84,1.16),steps=5)
        if n==0:
            # Javier: loose, springy curls in a wider crown. Some sit across
            # the temples, the rest turn back from the brow and break the rim.
            for k in range(46):
                x=rng.uniform(-69,69)
                y=rng.uniform(-84,46)
                f=sqrt(max(.30,1-(x/104)**2-((y-6)/128)**2))
                h=137*f
                amp=rng.uniform(9,24)
                flip=1 if rng.random()>.5 else -1
                self.lock([(x*.92,y+12,h-27),(x+amp*flip,y-20,h+amp),
                           (x-amp*flip,y-8,h+amp*1.54),(x-13*flip,y+11,h-6)],
                           rng.uniform(6,11),shade=rng.uniform(.75,1.28),steps=7)
            for i in range(18):
                x=(i-8.5)*7.7
                f=sqrt(1-(x/97)**2)
                z=46*f+rng.uniform(-4,6)
                y=5-86*f
                self.lock([(x*.83,y+11,z+9),(x+rng.uniform(-34,29),y-23,z+38),
                           (x*.88+12,y-12,z+58),(x*.81,y+14,z+57)],rng.uniform(10,17),11,
                           shade=rng.uniform(.8,1.2),steps=6)
                self.lock([(x*.95,y+2,z+20),(x-17,y-15,z+12),(x+11,y-22,z-9),
                           (x+12,y-3,z+1)],rng.uniform(3,6),4,shade=rng.uniform(.9,1.32),steps=6)
        if n in (2,3):
            # Asymmetrical swept forelocks. Nacho's fringe falls to the side
            # while Mihail's shorter hair is brushed up from the left temple.
            for i in range(15):
                x=(i-7)*8.8
                f=sqrt(1-(x/93)**2)
                z=53*f+rng.uniform(-5,5)
                y=6-83*f
                shade=rng.uniform(.84,1.20)
                if n==2:
                    left=smooth(46,8,x)
                    drift=mix(18,rng.uniform(-47,-21),left)
                    fall=29*math.exp(-((x-2)/31)**2)
                    end=max(-84,x+drift)
                    self.lock([(x*.86,y+18,z+18),(x+11,y-7,z+80),(end-4,y-42,z+45-fall),
                               (end,y+9,z+20-fall+rng.uniform(-10,6))],rng.uniform(9,17),10,
                               shade=shade,steps=8)
                    self.lock([(x,y+15,z+23),(x+3,y-12,z+57),(end+rng.uniform(-16,6),y-46,z+14-fall),
                               (end+9,y-4,z+15-fall)],rng.uniform(3,7),4,shade=shade*1.1,steps=8)
                else:
                    drift=rng.uniform(31,53)
                    self.lock([(x*.93-7,y+12,z+1),(x*.9-rng.uniform(4,17),y-24,z+23),
                             (x*.72+drift*.5,y+rng.uniform(-9,8),z+70),(x*.52+drift,y+31,z+24)],
                              rng.uniform(11,17),8,shade=shade*1.06,steps=8)
                    self.lock([(x*.88-9,y+6,z+9),(x*.85-9,y-22,z+20),
                             (x*.86+26,y-11,z+50),(x*.63+32,y+22,z+41)],
                              rng.uniform(4,7),4,shade=shade,steps=6)

    def long(self):
        rng=self.rng
        # Broad curtain below the crown, ending against the traps and collar.
        for layer in (0,1):
            for i in range(23):
                a=.92+4.44*(i+rng.uniform(-.17,.17))/22
                sx,sy=sin(a),-cos(a)
                w=84+layer*11
                h=rng.uniform(-193,-128)+38*layer+28*max(cos(a),0)
                offset=Vector((sx,sy,0))
                self.lock([(sx*62,sy*64,78),(sx*(w+23),sy*(w+12)+16,32),
                           (sx*w,sy*(w-10)+28,-84),(sx*(w+16),sy*(w+15)+54,h)],
                           rng.uniform(17,25),rng.uniform(9,14),hint=offset,
                           shade=rng.uniform(.82,1.28),steps=9)
        for sign in (-1,1):
            for j in range(10):
                q=j/9
                y=mix(-76,44,q)
                x=sign*(11+7*q)-7
                rootZ=116-56*(1-q)**3-19*q*q
                h=rng.uniform(-155,-86) if j>1 else rng.uniform(-57,-29)
                self.lock([(x,y,rootZ),(sign*108,y-21,166-25*q),
                           (sign*(84+5*sin(j*2.7)+3*sin(j)),y*.59,9+j),(sign*(92+5*q),y*.42+43,h)],22,13,
                           hint=(sign,-.58,.4),steps=10,shade=rng.uniform(.94,1.32))
            for j in range(3):
                self.lock([(-8+sign*18,-58,83),(sign*(55+j*6),-101,119),
                           (sign*101,-66,46),(sign*84,-12,-29-j*21)],
                           11-j,7,hint=(sign,-1,0),shade=1.28-j*.1,steps=9)

    def beard(self):
        if self.id!=4:return
        dense=self.id==4
        for sign in (-1,1):
            # Sideburn, along the jaw, then forward to the chin.
            w=78 if dense else 74
            for i in range(3):
                self.lock([(sign*(w-11),-18+i*5,25),(sign*(w+6-i*2),-34+i*6,-42-i*2),
                           (sign*(w+i*2),-29+i*7,-66+i*3),(sign*(w-28),-49,-109)],
                           9-i,4+i*.5,hint=(sign,0,0),kind=4,steps=8,shade=.92+.10*i)
            self.lock([(sign*65,-34,-54),(sign*67,-52,-103),(sign*41,-63,-116),
                       (sign*5,-61,-125)],16,7,hint=(sign,-1,0),kind=4,steps=8)
        if dense:
            for i in range(15):
                x=(i-7)*6.2
                y=-79+abs(x)*.32
                self.lock([(x,y+11,-86),(x,y-9,-99),(x*.95,y,-121),
                          (x*.65,y+21,-148+abs(x)*.4+self.rng.uniform(-6,6))],
                          9,6,hint=(0,-1,0),kind=4,steps=5,shade=self.rng.uniform(.95,1.31))

    def frames(self):
        for side in (-1,1):
            # Slight pantoscopic tilt, round lower rims and shallow top rims.
            loop=[]
            for j in range(28):
                a=2*pi*j/28
                x=34.3+26.8*cos(a)
                z=1.6+21.4*sin(a)-max(0,sin(a))**4*2.9
                loop.append((side*x, -86+(.14*x)-z*.07,z))
            self.lock(loop,2.1,1.65,hint=(0,-1,0),kind=3,uniform=True,closed=True,steps=28)
            self.lock([(side*59,-78,9),(side*76,-82,8),(side*81,-20,11),(side*84,26,4)],
                       2.1,1.7,hint=(0,0,1),kind=3,uniform=True)
            self.lock([(side*62,-79,9),(side*65,-79,9),(side*67,-77,9),(side*69,-74,9)],
                       1.15,1.12,hint=(0,0,1),kind=5,uniform=True,steps=3)
        self.lock([(-10,-84,9),(-5,-87,14),(5,-87,14),(10,-84,9)],2.3,1.7,hint=(0,-1,0),kind=3,uniform=True)

    def ears(self):
        # Integrated ear with rolled helix, concha and an attached lobe. The
        # inner rim receives a warmer occlusion tint in the portrait material.
        for side in (-1,1):
            root=72 if self.id==0 else 76
            rows=[]
            for idx,(radius,dx,brightness) in enumerate(((.25,-15,.69),(.94,-8,.81),
                    (1.0,1,.90),(.88,8,1.10),(.72,7,.98),(.64,3,.74),(.43,4,.86),(.26,0,.60),(.12,-1,.59))):
                row=[]
                for i in range(15):
                    a=i*2*pi/15
                    y=radius*15.3*cos(a)*(1+.18*sin(a))
                    z=radius*29*sin(a)
                    x=root+dx+z*.102+y*.33+1.6*math.cos(a-.43)
                    row.append(self.vertex((x*side,10+y+z*.14,-13+z),
                               (brightness,.7),[240,194,163],2))
                rows.append(row)
            self.tube(rows)

    def separate_layers(self):
        # Move entire guide shells, never individual tips, when parallel
        # facets from two neighbouring clumps kiss. Distances are in metres.
        from mathutils.bvhtree import BVHTree
        for iteration in range(10):
            bvh=BVHTree.FromPolygons(self.pts,self.tri,all_triangles=True,epsilon=.000085)
            shift={}
            for i,j in sorted(bvh.overlap(bvh)):
                if j<=i: continue
                a,b,c=self.tri[i];d,e,f=self.tri[j]
                u,v=self.parts[a],self.parts[d]
                if u==v or v in shift:continue
                ps=self.pts
                n=(ps[b]-ps[a]).cross(ps[c]-ps[a]).normalized()
                m=(ps[e]-ps[d]).cross(ps[f]-ps[d]).normalized()
                if abs(n.dot(m))<.9984:continue
                center=(ps[d]+ps[e]+ps[f]-ps[a]-ps[b]-ps[c])/3
                if abs(center.dot(n))>.00042:continue
                shift[v]=n*(.00058 if center.dot(n)>0 else -.00058)
            if not shift:break
            for i,s in enumerate(self.parts):
                if s in shift:self.pts[i]+=shift[s]

    def build(self,id):
        self.cap()
        if self.id==4:self.long()
        else:self.short()
        self.beard()
        if self.id==0:self.frames()
        self.ears()
        self.separate_layers()
        me=bpy.data.meshes.new(id)
        me.from_pydata(self.pts,[],self.tri)
        me.update()
        bm=bmesh.new();bm.from_mesh(me);bm.faces.ensure_lookup_table()
        bmesh.ops.recalc_face_normals(bm,faces=bm.faces[:]);bm.normal_update()
        for f in bm.faces:f.smooth=True
        bm.to_mesh(me);bm.free();me.update()
        assert len(me.vertices)==len(self.attrs)
        stream=bytearray(struct.pack('<II',len(me.vertices),len(me.polygons)))
        attr=me.color_attributes.new(name='Tint',type='BYTE_COLOR',domain='POINT')
        for v,(uv,tint,kind) in zip(me.vertices,self.attrs):
            attr.data[v.index].color_srgb=tuple(c/255 for c in tint)+(1.,)
            x,y,z=v.co
            nx,ny,nz=v.normal
            stream.extend(struct.pack('<8f4B',x,y,-z,nx,ny,-nz,*uv,*tint,kind))
        for f in me.polygons:
            a,b,c=f.vertices
            stream.extend(struct.pack('<3H',a,c,b))
        obj=bpy.data.objects.new(id,me);bpy.context.scene.collection.objects.link(obj)
        mat=bpy.data.materials.new(name=id)
        mat.diffuse_color=tuple(pow(c/255,2.2) for c in SWATCHES[self.id])+(1,)
        me.materials.append(mat)
        return obj,stream


def main():
    parser=argparse.ArgumentParser()
    parser.add_argument('--audit',type=Path)
    parser.add_argument('--output',type=Path,default=Path('Tools/Portraits/Styles'))
    parser.add_argument('--preview',type=Path,default=Path('Temp/RosterStudy'))
    parser.add_argument('--wire',action='store_true')
    args=parser.parse_args(sys.argv[sys.argv.index('--')+1:])
    args.output.mkdir(exist_ok=True,parents=True)
    args.preview=args.preview.resolve()
    args.preview.mkdir(exist_ok=True,parents=True)
    if args.audit:
        sys.path.insert(0,str(args.audit))
        import qa_check,review_shots
    for ob in list(bpy.context.scene.objects):bpy.data.objects.remove(ob,do_unlink=True)
    report={}
    for i,id in enumerate(HEROES):
        ob,stream=Groom(i).build(id)
        ob.location.x=(i-2)*.34
        bpy.context.view_layer.update()
        if args.audit:
            qa=qa_check.run(objects=[id],profile='game',uv=False,eps=.00004,tol=.005)
            for version in range(1,10):
                if qa['pass'] and not qa['back_to_back']:break
                # Choose a curl distribution without near-coplanar overlaps.
                bpy.data.objects.remove(ob,do_unlink=True)
                ob,stream=Groom(i,version).build(id)
                ob.location.x=(i-2)*.34
                bpy.context.view_layer.update()
                qa=qa_check.run(objects=[id],profile='game',uv=False,eps=.00004,tol=.005)
            report[id]=qa
            print(id,len(ob.data.polygons),qa['pass'],str(qa['errors'])[:140],str(qa['warnings'])[:140])
        (args.output/(id+'.groom')).write_bytes(stream)
    if args.audit:
        (args.preview/'GroomInspection.json').write_text(json.dumps(report,indent=2))
        if args.wire:
            for style in ('random','wire'):
                review_shots.run(objects=list(HEROES),mode=style,views=['front','back'],res=1024,
                                 out=str(args.preview/('Hair_'+style+'.png')))
    if args.audit and any(not o['pass'] for o in report.values()):
        raise RuntimeError('Review the groom audit before importing')

if __name__=='__main__':main()

