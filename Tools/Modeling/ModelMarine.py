"""Orcos 4 · Procedural Salou fleet. Blender 5.2, metres. Forward +Y, up +Z.

From the project directory:
  blender --background --factory-startup --python-exit-code 1 \
    --python Tools/Modeling/ModelMarine.py -- \
    --output Assets/Resources/SalouMarine.saloufleet

Optional --audit <directory containing qa_check.py> and --preview Temp/FleetReview
operate on the Blender meshes. No external models or textures. Material categories,
colour and split normals travel in the vertex stream. Teak, tread and glass shading
are generated in object space in HarbourFinish.shader, so the models need no UV maps.
"""

import argparse
import json
import math
from math import cos, sin, pi
from pathlib import Path
import struct
import sys

import bmesh
import bpy
from mathutils import Vector

# sRGB, finish code. The paint swatches serve as previews in Blender.
# In game the boat's original stripe colour is applied by the shared material.
PALETTE = {
    'shell': ('F4F4EF', 0), 'shade': ('B7C7CA', 0), 'ivory': ('E0DECC', 0),
    'paint': ('12689A', 1), 'steel': ('C4D0D6', 2), 'glass': ('1D4656', 3),
    'teak': ('CB945F', 4), 'pad': ('3A4753', 5), 'seat': ('202936', 6),
    'vinyl': ('E5D6BC', 6), 'canvas': ('234063', 7), 'sail': ('F1EEDD', 7),
    'rope': ('927865', 7), 'green': ('2DE6A0', 8), 'red': ('EF4939', 8),
    'lamp': ('FFF2CC', 8), 'thread': ('A2C0D4', 9), 'trim': ('182532', 10),
    'black': ('0B151E', 6), 'navy': ('17314F', 0), 'stripe': ('F6B746', 0),
    'rescue': ('FB5721', 0), 'bronze': ('D6AF70', 2), 'fender': ('DFEAE6', 6),
    'panel': ('426275', 3), 'keel': ('254B61', 0), 'accent': ('044E7B', 11),
}
SIDES = (-1, 1)


def rgb(key):
    return tuple(bytes.fromhex(PALETTE[key][0]))


def material(key):
    m = bpy.data.materials.get(key)
    if not m:
        m = bpy.data.materials.new(name=key)
        m.diffuse_color = [pow(c / 255, 2.2) for c in rgb(key)] + [1]
    return m


def rings_xz(w, lo, hi, vx=0, corner=.24):
    """Octagonal station, ordered from the chines towards the sheer line."""
    d = (hi - lo) * corner
    if not corner:
        return [(vx-w, lo), (vx+w, lo), (vx+w, hi), (vx-w, hi)]
    return [(vx-w*(1-corner), lo), (vx+w*(1-corner), lo),
            (vx+w, lo+d), (vx+w, hi-d), (vx+w*(1-corner), hi),
            (vx-w*(1-corner), hi), (vx-w, hi-d), (vx-w, lo+d)]


class Form:
    """One indexed mesh per LOD. All parts stay in their common local space."""

    def __init__(self, lod):
        self.lod = lod
        self.near = lod == 0
        self.detail = lod < 2
        self.v, self.faces, self.finish, self.smoothing = [], [], [], []

    def face(self, indices, key, smooth):
        self.faces.append(indices)
        self.finish.append(key)
        self.smoothing.append(smooth)

    def skin(self, rings, key, caps=True, smooth=53):
        """Loft closed sections with optional per-strip finish and fan end caps."""
        n = len(rings[0])
        base = len(self.v)
        for j, section in enumerate(rings):
            assert len(section) == n
            self.v.extend(section)
            if j == 0:
                continue
            start = base + (j-1)*n
            for i in range(n):
                a, b = start + i, start + (i+1) % n
                k = key(j-1, i) if callable(key) else key
                self.face((a, b, b+n, a+n), k, smooth)
        if caps:
            for j in (0, len(rings)-1):
                start = base + j*n
                k = key(0 if not j else j-1, 0) if callable(key) else key
                if n == 4:
                    self.face(tuple(range(start, start+4)), k, 0)
                    continue
                center = sum((Vector(v) for v in rings[j]), Vector()) / n
                end = len(self.v)
                self.v.append(tuple(center))
                for i in range(n):
                    f = key(0 if not j else j-1, i) if callable(key) else key
                    self.face((start+i, start+(i+1) % n, end), f, 0)

    def box(self, c, size, key, corner=0):
        x, y, z = c
        w, d, h = [f / 2 for f in size]
        chamfer = min(corner, w*.76, d*.76, h*.76) if self.near else 0
        if chamfer == 0:
            self.skin([[(x+i*w, y+j*d, z+dz) for i,j in [(-1,-1),(1,-1),(1,1),(-1,1)]]
                       for dz in (-h,h)], key, smooth=0)
            return
        rings = []
        for dz, inset in [(-h, chamfer*.78), (-h+chamfer, 0),
                          (h-chamfer, 0), (h, chamfer*.78)]:
            a, b, r = w-inset, d-inset, chamfer-inset*.7
            rings.append([(x+dx,y+dy,z+dz) for dx,dy in
                          [(a-r,-b),(a,-b+r),(a,b-r),(a-r,b),
                           (-a+r,b),(-a,b-r),(-a,-b+r),(-a+r,-b)]])
        self.skin(rings, key)

    def body(self, stations, key, corner=.24, x=0, smooth=56):
        if not self.detail:
            corner = 0
        self.skin([[(dx, y, z) for dx,z in rings_xz(w, lo, hi, x, corner)]
                   for y,w,lo,hi in stations], key, smooth=smooth)

    def tube(self, path, radius, key, n=6, closed=False):
        """Parallel-transport cross sections, optional variable-radius schedule."""
        pts = [Vector(p) for p in path]
        n = max(3, n - 2*self.lod)
        axis = None
        rings = []
        for i,p in enumerate(pts):
            prev = pts[i-1] if i > 0 or closed else p
            nxt = pts[(i+1) % len(pts)] if i+1 < len(pts) or closed else p
            tangent = ((p-prev).normalized()+(nxt-p).normalized()).normalized()
            if axis is None:
                axis = Vector((0,0,1)) if abs(tangent.z)<.87 else Vector((1,0,0))
            axis = (axis - tangent * axis.dot(tangent)).normalized()
            if axis.length < .5:
                axis = tangent.orthogonal().normalized()
            other = tangent.cross(axis)
            rad = radius[i] if isinstance(radius, list) else radius
            rings.append([tuple(p + (axis*cos(j*2*pi/n) + other*sin(j*2*pi/n))*rad)
                          for j in range(n)])
        if not closed:
            self.skin(rings, key, smooth=88)
            return
        base = len(self.v)
        self.skin(rings, key, caps=False, smooth=88)
        tail = base + (len(rings)-1)*n
        for i in range(n):
            j = (i+1) % n
            self.face((tail+i,tail+j,base+j,base+i),key,88)

    def rail(self, path, floor, radius=.021, key='steel'):
        self.tube(path,radius,key)
        for p in path:
            self.tube([(p[0],p[1],floor(p) if callable(floor) else floor),(p[0],p[1],p[2]-.0081)],
                      radius*.88,key,5)

    def tire(self, x, y, z, r=.32, side=1):
        path = [(x,y+r*cos(j*2*pi/20),z+r*sin(j*2*pi/20)) for j in range(20)]
        self.tube(path, r*.205, 'rescue', 8, True)
        for dy,dz in [(1,0),(-1,0),(0,1),(0,-1)]:
            self.tube([(x,y+dy*r-dz*r*.145,z+dz*r+dy*r*.145),
                       (x,y+dy*r+dz*r*.145,z+dz*r-dy*r*.145)],r*.223,'shell',8)

    def finish_object(self, name):
        m = bpy.data.meshes.new(name)
        m.from_pydata(self.v, [], self.faces)
        if m.validate():
            raise ValueError(f"{name}: unexpected topology repair")
        keys = list(dict.fromkeys(self.finish))
        for key in keys:
            m.materials.append(material(key))
        mapping = {k:i for i,k in enumerate(keys)}
        m.polygons.foreach_set('material_index', [mapping[k] for k in self.finish])
        bm = bmesh.new()
        bm.from_mesh(m)
        bm.faces.ensure_lookup_table()
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
        bm.normal_update()
        for f in bm.faces:
            f.smooth = True
        for e in bm.edges:
            cutoff = min((self.smoothing[f.index] for f in e.link_faces), default=0)
            e.smooth = e.is_manifold and e.calc_face_angle(0) < math.radians(cutoff)
        bm.to_mesh(m)
        bm.free()
        m.update()
        ob = bpy.data.objects.new(name, m)
        bpy.context.scene.collection.objects.link(ob)
        return ob


def pack(ob):
    """Unity stream: x,y,z / normal / Color32, then 16-bit triangle indices.
    Z-up to Y-up swaps handedness, so reverse triangle winding too.
    """
    me = ob.data
    me.calc_loop_triangles()
    index, faces, data = {}, [], bytearray()
    for tri in me.loop_triangles:
        k = me.materials[me.polygons[tri.polygon_index].material_index].name
        for li in (tri.loops[0], tri.loops[2], tri.loops[1]):
            v = me.loops[li].vertex_index
            n = me.corner_normals[li].vector
            key = (v, k, *(round(c,4) for c in n))
            if key not in index:
                index[key] = len(index)
                p = me.vertices[v].co
                data += struct.pack('<6f4B', p.x, p.z, p.y, n.x, n.z, n.y, *rgb(k), PALETTE[k][1])
            faces.append(index[key])
    assert len(index) < 65535
    return (struct.pack('<2I', len(index), len(faces)) + data +
            struct.pack(f'<{len(faces)}H', *faces))


def jet(b, sport):
    """PWC keel matches the two 23° timber top faces in SalouAccess.Cradle.
    The cradle is independently pitched 7° towards the water by the scene rig.
    """
    h = .073 if not sport else .068
    u = .272 if not sport else .253
    k = math.tan(math.radians(23))
    s = 1 if not sport else 3.05 / 3.28
    sections = [
        (-1.59,.43,.042,.355),(-1.43,.526,.014,.37),(-1.14,.554,0,.39),
        (-.53,.57,0,.398),(.09,.586,0,.417),(.49,.592,.013,.456),
        (.88,.561,.059,.512),(1.2,.456,.15,.546),(1.45,.306,.244,.559),
        (1.589,.168,.34,.546),(1.64,.046,.414,.533)]
    if not b.detail:
        sections = [sections[i] for i in (0,2,4,6,8,10)]
    hull = []
    for y,w,d,z in sections:
        # Keep a flat contact patch over both runners; the first station is
        # deliberately above the bearing plane at the transom and the bow.
        outer = w*.76
        inner = min(.16,w*.38)
        half = [(w*.15,d), (inner, max(.006,(h+k*(inner*s-u))/s)+d),
                (outer, max(.012,(h+k*(outer*s-u))/s)+d),
                (w*.94,z-.147+d*.19), (w*.987,z-.087), (w*1.012,z-.074),
                (w*1.012,z-.025), (w*.98,z), (w*.88,z+.01)]
        if not b.detail:
            half = [half[i] for i in (0,1,2,4,6,8)]
        hull.append([(s*x,s*y,s*a) for x,a in half]+[(-s*x,s*y,s*a) for x,a in reversed(half)])
    def colour(j,i):
        i = min(i, len(hull[0])-2-i)
        if not b.detail:
            return ['keel','keel','shell','trim','paint','pad'][i]
        if sport and i in (2,3):
            return 'accent'
        return ['keel','keel','shade','shell','shell','trim','paint','paint','pad'][i]
    b.skin(hull,colour)
    # upper shells, kneepads and a sculpted stepped tandem saddle
    a = len(b.v)
    b.body([(-1.37,.265,.316,.484),(-1.23,.338,.354,.596),
            (-.81,.321,.381,.665),(-.22,.265,.395,.637),
            (.12,.21,.401,.68),(.51,.32,.418,.83),(.78,.385,.454,.81),
            (1,.388,.471,.739),(1.41,.244,.511,.607),(1.55,.113,.52,.558)],'paint',.31)
    b.body([(-1.246,.18,.516,.614),(-1.164,.286,.535,.728),
            (-1,.302,.547,.77),(-.8,.283,.569,.74),
            (-.674,.257,.551,.72),(-.5,.219,.558,.668),(-.19,.225,.566,.677),
            (.029,.211,.58,.735),(.193,.16,.667,.793),(.25,.095,.646,.739)],
           lambda j,i: 'accent' if j<4 and i not in (0,4) else 'seat',.31)
    b.body([(.15,.168,.566,.793),(.405,.325,.642,.929),(.56,.374,.626,.981),
            (.76,.349,.639,.917),(1.18,.225,.575,.717),(1.44,.076,.544,.596)],
           'shell' if sport else 'trim',.28)
    b.body([(.435,.24,.837,.95),(.55,.278,.854,1.067 if not sport else 1.02),
            (.681,.246,.86,.97),(.86,.111,.793,.879)],'glass',.32)
    b.tube([(0,.41,.777),(0,.255,.967)], [.103,.081], 'black',10)
    b.tube([(-.405,.139,.938),(-.237,.218,.961),(0,.263,.954),
            (.237,.218,.961),(.405,.139,.938)],.028,'steel',8)
    if b.detail:
        b.box((0,-1.436,.38),(.76,.27,.055),'pad',.022)
        b.tube([(0,-1.54,.164),(0,-1.641,.16)], [.115,.091],'trim',12)
        b.tube([(0,-1.625,.16),(0,-1.649,.16)],.069,'black',10)
        b.tube([(-.242,-1.14,.577),(-.33,-1.26,.604),(-.261,-1.405,.548),
                (.261,-1.405,.548),(.33,-1.26,.604),(.242,-1.14,.577)],.028,'seat',7)
        for t in SIDES:
            b.tube([(t*.255,.207,.96),(t*.423,.131,.938)],.045,'black',10)
            # two-tone shoulder fins and side mirrors
            b.body([(-1.21,.026,.478,.527),(-.86,.064,.473,.582),
                    (-.46,.06,.432,.515),(-.21,.039,.41,.445)],'accent',.3,x=t*.281)
            b.body([(.396,.07,.558,.673),(.527,.151,.566,.778),
                    (.746,.16,.595,.807),(.988,.118,.549,.701),
                    (1.157,.034,.55,.613)],'paint',.33,x=t*.339)
            b.body([(.335,.035,.751,.818),(.371,.115,.739,.85),
                    (.472,.119,.725,.843),(.678,.042,.69,.761)],'trim',.31,x=t*.451)
            b.box((t*.451,.354,.795),(.16,.031,.072),'panel',.013)
            # flared footwells and moulded water channels
            b.body([(-1.275,.083,.349,.403),(-1.05,.118,.374,.423),
                    (-.381,.136,.398,.424),(.134,.147,.412,.45),
                    (.396,.098,.437,.54),(.574,.057,.434,.591)],'pad',.18,x=t*.383)
            b.tube([(t*.486,-1.325,.377),(t*.528,-.487,.414),
                    (t*.549,.031,.449),(t*.515,.391,.536),(t*.426,.653,.651)],
                   .033,'paint',6)
            b.tube([(t*.388,.52,.719),(t*.407,.77,.796),
                    (t*.367,.945,.705),(t*.24,1.203,.602)],.015,'shell',6)
            if b.near:
                for i in range(6):
                    y=-1.047+.196*i
                    z = .425 + max(y+.381,0)*.05
                    b.tube([(t*.301,y,z),(t*.45,y+.034,z+.0017)],
                           .011,'trim',5)
                b.tube([(t*.255,-1.423,.556),(t*.168,-1.423,.556)],.017,'red',6)
                for i in range(4):
                    b.tube([(t*.484,.592+.051*i,.694),(t*.49,.649+.051*i,.755)],
                           .011,'black',5)
                b.tube([(t*.176,-1.128,.739),(t*.18,-.882,.753),
                        (t*.152,-.698,.725),(t*.145,-.49,.669),
                        (t*.135,-.182,.678),(t*.136,.029,.739)],.009,'thread',6)
                b.tube([(t*.294,.188,.925),(t*.327,.242,.905),
                        (t*.416,.214,.903)],.009,'steel',5)
        if b.near:
            for i in range(4):
                b.box((0,-1.523+i*.052,.406),(.69,.009,.006),'black')
            b.body([(.891,.039,.817,.85),(1.15,.053,.68,.754),(1.435,.025,.561,.609)],'paint',.25)
            b.box((0,.445,.959),(.223,.042,.081),'trim',.014)
            b.box((0,.42,.966),(.172,.015,.045),'panel',.005)
    b.v[a:] = [(x*s,y*s,z*s) for x,y,z in b.v[a:]]

def hull(b, length, beam, kind):
    """Rounded transom, planing chines, a rising sheer and a narrow stem."""
    sail=kind in ('Sloop','Regatta')
    fishing=kind=='Fisher'
    low=kind in ('Runabout','Regatta')
    level=.872 if low else 1.066 if sail else 1.198 if fishing else 1.18
    pitch=.41 if fishing else .24 if sail else .365
    w=beam/2
    tail=.57 if sail else .81 if fishing else .85
    stations=[(-.5,tail,.208),(-.477,tail+.063,.102),(-.357,.958,.031),
              (-.21,.992,.005),(-.064,1,0),(.108,.981,.017),(.216,.916,.057),
              (.315,.78,.111),(.397,.56,.196),(.464,.282,.346),(.50,.022,.538)]
    if not b.detail:stations=[stations[i] for i in [0,2,4,6,8,9,10]]
    sections=[]
    def sheer(t):
        return level+pitch*(max(0,(t+.13)/.63)**2.32) + (.078 if sail else .03)*max(0,-t*2)**3
    for t,span,floor in stations:
        ht=sheer(t)
        x=w*span
        z=floor
        y=t*length
        # The forward sections narrow into a raked cutwater, leaving room
        # for a stepped rubbing strake above the cove stripe.
        station=[(.054,z),(.58,z+.16*(ht-z)),(.831,z+.34*(ht-z)),
                 (.95,ht-.50),(.981,ht-.412),(.989,ht-.338),
                 (.995,ht-.172),(1.004,ht-.158),(1.004,ht-.094),
                 (.975,ht-.073),(.95,ht),(.805,ht+.006)]
        if not b.detail:station=[station[i] for i in [0,2,4,6,8,10]]
        row=[(x*xx,y-.17*max(0,2*t)**5*(ht-h),h) for xx,h in station]
        sections.append(row+[(-p,q,r) for p,q,r in reversed(row)])
    def colour(j,i):
        index=min(i,len(sections[j])-2-i)
        if index<=0:return 'keel'
        if not b.detail:
            return ['keel','shade','paint','trim','shell','ivory'][index]
        if index==1:return 'shade' if not low else 'accent'
        if index==2:return 'paint' if (not sail and not fishing) or low else 'shell'
        if index in (3,4):return 'paint' if index==4 else 'shell'
        if index in (6,7,8):return 'trim' if index==7 else 'steel'
        if index==10:return 'shell'
        if index==11:return 'teak' if not fishing else 'ivory'
        return 'shell'
    b.skin(sections,colour,smooth=43)
    # Aft boarding platform, recessed transom panel, swim ladder.
    b.body([(-length*.5-.38,w*tail*.84,.51,.61),(-length*.5-.31,w*tail*.99,.48,.61),
            (-length*.5+.098,w*tail,.47,.61)],'shell',.11)
    if not b.detail:return level
    b.box((0,-length*.5-.194,.616),(w*tail*1.72,.314,.031),'teak',.013)
    b.box((0,-length*.5-.027,level-.213),(w*tail*1.27,.065,.204),'navy',.028)
    if b.near:
        for i in range(4):
            b.box(((i-1.5)*.084,-length*.5-.064,level-.217),(.054,.015,.075),'steel',.006)
        for t in (0,1):
            x=.24+t*.32
            b.tube([(x,-length*.5-.42,.068),(x,-length*.5-.42,.66),
                    (x,-length*.5-.37,.76),(x,-length*.5-.17,.758),(x,-length*.5-.14,.613)],.024,'steel')
        for h in (.18,.39,.57):
            b.tube([(.24,-length*.5-.42,h),(.56,-length*.5-.42,h)],.021,'pad')
    for s in SIDES:
        rail=[(s*span*w*.91,t*length,sheer(t)+(.56 if sail or fishing else .451))
              for t,span,z in stations[1:] if t>=(-.4 if sail or fishing else -.215)]
        b.rail(rail,lambda p:sheer(p[1]/length)-.023,.020 if b.near else .029)
        if b.near:
            b.tube([(x,y,z-.237) for x,y,z in rail],.009,'steel')
            for t,span,z in (stations[1],stations[4],stations[8]):
                x=s*span*w*.869;y=t*length;h=sheer(t)
                b.box((x,y,h+.011),(.097,.225,.046),'steel',.014)
                b.tube([(x,y-.128,h+.074),(x,y+.128,h+.074)],.025,'steel')
                for k in SIDES:b.tube([(x,y+k*.042,h+.018),(x,y+k*.042,h+.073)],.021,'steel')
            for t in (-.188,.02,.19):
                # Insets in the sheer rather than decals floating above it.
                x=w*(1-(.04 if t>.14 else 0))
                y=t*length;h=sheer(t)-.247
                b.tube([(s*(x-.101),y,h),(s*(x+.009),y,h)],.081,'steel',10)
                b.tube([(s*(x+.006),y,h),(s*(x+.018),y,h)],.060,'glass',10)
            b.box((s*w*.884,.116*length,sheer(.116)+.038),(.071,.145,.089),
                  'red' if s<0 else 'green',.02)
        if not sail and not fishing:
            a=w*tail*.84
            b.rail([(s*a,-length*.5+.143,level+.89),(s*w*.84,-length*.373,level+.875),
                    (s*w*.872,-length*.251,level+.864)],level-.018,.023)
        # Hanging vinyl fenders with two small dark eyes at either end.
        for t,span in ((-.35,.961),(-.063,1),(.215,.916)):
            if not b.near and t<-.3:continue
            y=t*length;h=sheer(t);x=span*w+.134
            b.tube([(s*(x-.23),y,h+.012),(s*x,y,h-.074)],.017,'rope')
            b.tube([(s*x,y,h+a) for a in [-.71,-.635,-.561,-.179,-.101,-.061]],
                  [.052,.104,.123,.123,.097,.043],'fender',9)
            if b.near:
                for a in (-.611,-.119):
                    b.tube([(s*x,y,h+a-.018),(s*x,y,h+a+.015)],.117,'navy',9)
    b.tube([(rail[-1][0]+.008,rail[-1][1],rail[-1][2]),(-rail[-1][0]-.008,rail[-1][1],rail[-1][2])],.021,'steel')
    if b.near:
        b.box((0,length*.449,sheer(.449)+.009),(.224,.39,.113),'steel',.028)
        b.tube([(0,length*.421,sheer(.449)-.036),(0,length*.421,sheer(.449)+.129)],.082,'pad',9)
    return level


def bench(b, x, y, h, width, facing=1):
    b.box((x,y,h+.171),(width,.486,.38),'ivory',.054)
    b.box((x,y,h+.383),(width+.018,.506,.139),'vinyl',.055)
    b.box((x,y-.215*facing,h+.568),(width,.142,.451),'vinyl',.055)
    if b.near:
        b.box((x,y-.151*facing,h+.681),(width*.95,.031,.066),'paint',.011)
        for s in SIDES:
            b.box((x+s*(width*.5-.09),y,h+.539),(.119,.45,.197),'ivory',.042)


def canopy(b,w,rear,front,base,top,key):
    # Three softly crowned canvas bays set over a folding frame.
    for s in SIDES:
        if b.detail:
            for y in (rear+.09,front-.09):
                b.tube([(s*w*.84,y+.272,base),(s*w*.938,y,top)],.032,'steel')
            b.tube([(s*w*.84,rear+.362,base+.04),(s*w*.942,rear+.91,top)],.019,'steel')
        else:
            b.box((s*w*.86,rear+.3,(base+top)/2),(.088,.09,top-base),'steel')
    for k in range(3 if b.detail else 1):
        p=(front-rear)/(3 if b.detail else 1)
        y=rear+k*p
        b.body([(y+.004,w*.974,top-.071,top+.018),(y+p*.5,w,top-.048,top+.087),
                (y+p-.004,w*.987,top-.075,top+.015)],key,.12)
    if b.detail:
        for s in SIDES:b.box((s*w*.962,(front+rear)/2,top-.019),(.046,front-rear,.145),'canvas',.018)


def cabin(b, w, aft, fore, h, height, flying=False, wheelhouse=False):
    """Stacked, tapered ribbon windows with a pronounced forward rake."""
    s=height
    back=aft+.092;front=fore-.089
    r=.142 if wheelhouse else .323
    upper=front-(fore-aft)*r
    b.body([(aft,w*.923,h-.037,h+.492*s),(aft+.338,w,h-.043,h+.538*s),
           (fore-.41,w*.846,h-.042,h+.507*s),(fore,w*.643,h-.022,h+.366*s)],'shell',.11)
    # Four window decks form one clean, sweeping strip of smoked glass.
    glazing=[]
    for z,lo,hi,width in [(.401,back,front,.943),(.516,back+.063,front-.088,.972),
                           (.89,back+.18,upper,.855),(.951,back+.237,upper-.174,.806)]:
        row=[(-.83,lo),(.83,lo),(1,lo+.193),(.954,hi-.516),(.655,hi-.126),
             (0,hi),(-.655,hi-.126),(-.954,hi-.516),(-1,lo+.193)]
        glazing.append([(x*w*width,y,h+z*s) for x,y in row])
    b.skin(glazing,'glass',smooth=36)
    roof=h+s*.914
    b.body([(aft-.2,w*.907,roof-.041,roof+.054),(aft+.321,w*.996,roof-.079,roof+.122),
            (upper-.097,w*.796,roof-.041,roof+.104),(upper+.175,w*.656,roof-.051,roof+.038)],
           'shell',.19)
    if b.detail:
        for side in SIDES:
            for a in (.083,.411,.817):
                y=back+(front-back)*a;yt=back+.187+(upper-.17-back-.187)*a
                b.tube([(side*w*(.992-.05*a),y,h+s*.485),
                        (side*w*(.86-.038*a),yt,h+s*.926)],
                        .038 if a!=.083 else .066,'shell')
            b.box((side*w*.891,(back+upper)*.5,roof-.027),(.091,upper-back,.061),'paint',.017)
        b.tube([(0,front+.009,h+s*.44),(0,upper+.015,h+s*.916)],.041,'steel')
        b.box((0,back+.018,h+.47*s),(.092,.17,s*.874),'steel',.021)
        b.box((0,back+.04,h+.415*s),(.754,.183,s*.818),'glass',.026)
        if b.near:
            for side in SIDES:
                b.box((side*.377,back-.045,h+.427*s),(.037,.067,s*.827),'steel',.012)
            b.box((.261,back-.057,h+.48*s),(.044,.064,.209),'steel',.012)
    if flying:
        b.body([(back+.39,w*.65,roof+.006,roof+.396),(upper-.43,w*.71,roof+.019,roof+.487),
                (upper-.01,w*.52,roof+.057,roof+.298)],'shell',.17)
        if b.detail:
            for side in SIDES:
                b.rail([(side*w*.815,back+.067,roof+.768),(side*w*.843,back+1.17,roof+.792),
                        (side*w*.694,upper-.711,roof+.738)],roof-.009,.021)
            b.tube([(-w*.815-.011,back+.067,roof+.768),(w*.815+.011,back+.067,roof+.768)],.021,'steel')
            bench(b,0,back+.773,roof+.31,w*1.128)
            b.body([(upper-.951,w*.653,roof+.42,roof+.558),
                    (upper-.614,w*.686,roof+.409,roof+.658),
                    (upper-.258,w*.516,roof+.363,roof+.531)],'glass',.21)
        roof+=.396
    if b.detail:
        # Radar radome, GPS stalk and the narrow VHF whip.
        y=back+.271
        b.tube([(0,y,roof-(.48 if flying else .083)),(0,y,roof+.25)],[.122,.095],'steel')
        b.tube([(0,y,roof+.22),(0,y,roof+.29),(0,y,roof+.411),(0,y,roof+.451)],
               [.202,.267,.256,.192],'shell',12)
        b.tube([(.392,y,roof-(.47 if flying else .096)),(.392,y-.167,roof+.865)],[.032,.009],'steel')
        b.tube([(-.32,y,roof-(.47 if flying else .109)),(-.32,y-.028,roof+.369)],.029,'steel')
        b.tube([(-.32,y-.028,roof+.34),(-.32,y-.028,roof+.46)],.048,'lamp')
    return roof


def yacht(b, kind):
    length,beam = {'Flybridge':(11.04,3.03),'Sports':(10.03,2.95),'Cabin':(8.86,3.13),
                   'Runabout':(9.92,2.70),'Fisher':(9.04,3.12)}[kind]
    h=hull(b,length,beam,kind)
    aft=-.5*length
    w=.5*beam
    if kind=='Fisher':
        top=cabin(b,1.10,-.84,2.27,h,1.851,wheelhouse=True)
        b.body([(2.17,1.03,h-.03,h+.29),(2.87,.82,h+.032,h+.321),
                (3.423,.51,h+.09,h+.218)],'ivory',.17)
        if b.detail:
            # Working transom with fish boxes, pot winch and an orange float.
            for s in SIDES:
                b.box((s*1.173,-2.36,h+.219),(.278,3.30,.471),'shell',.04)
                b.box((s*1.173,-2.36,h+.47),(.306,3.334,.07),'teak',.021)
            for x,y in [(-.646,-3.35),(-.676,-2.75),(.39,-3.46)]:
                b.box((x,y,h+.18),(.77,.491,.39),'pad',.07)
                b.box((x,y,h+.394),(.792,.505,.081),'paint',.018)
            b.box((0,-1.47,h+.321),(1.432,.725,.68),'shell',.071)
            b.box((0,-1.47,h+.689),(1.493,.789,.093),'teak',.026)
            b.tube([(0,-.116,top-.17),(0,-.146,top+1.846)],[.079,.042],'shell',8)
            b.tube([(-.9,-.146,top+1.22),(.917,-.146,top+1.22)],.036,'steel')
            b.tube([(0,-.146,top+1.81),(0,-.146,top+1.947)],.062,'red')
            b.tube([(1.03,-2.74,h),(1.06,-2.75,h+1.92),(1.031,-2.98,h+2.18),
                    (.70,-4.406,h+2.26)],.062,'steel')
            b.tube([(.70,-4.406,h+2.243),(.70,-4.406,h+.67)],.016,'rope')
            if b.near:
                for s in SIDES:
                    b.tire(s*1.126,-.094,h+.788,.255)
                    b.tube([(s*.931,-3.909,h-.014),(s*1.164,-4.832,h+2.876)],
                           [.034,.009],'black')
                for i in range(3):
                    x=-.38+.311*i
                    b.tube([(x,-4.051,h-.007),(x,-4.051,h+.175),(x,-4.051,h+.421),
                            (x,-4.051,h+.461)],[.083,.144,.139,.076],'rescue',9)
        return
    if kind=='Runabout':
        b.body([(-1.04,1.063,h-.055,h+.618),(.331,1.13,h-.037,h+.641),
                (2.43,.888,h+.041,h+.451),(3.277,.676,h+.107,h+.318)],'shell',.24)
        b.body([(-1.064,1.027,h+.496,h+.683),(-.583,1.136,h+.523,h+1.215),
                (.65,1.015,h+.518,h+1.314),(1.682,.895,h+.387,h+.599)],'glass',.11)
        canopy(b,1.138,-3.89,-.644,h+.028,h+1.899,'canvas')
        if b.detail:
            bench(b,0,-4.364,h,1.974)
            bench(b,0,-1.412,h,1.711,-1)
            b.tube([(0,-2.739,h-.02),(0,-2.739,h+.581)],.062,'steel')
            b.box((0,-2.739,h+.619),(.837,.706,.09),'teak',.033)
    else:
        flying=kind=='Flybridge'
        sport=kind=='Sports'
        rear=-2.582 if flying else -2.175 if sport else -1.383
        front=3.12 if flying else 2.71 if sport else 1.916
        height=1.644 if flying else 1.246 if sport else 1.637
        cabin(b,w*.867,rear,front,h,height,flying,not sport and not flying)
        if b.detail:
            for s in SIDES:
                b.body([(aft+.155,.122,h-.052,h+.393),
                        (rear-.436,.172,h-.022,h+.583),
                        (rear+.594,.16,h-.021,h+.687)],
                        'shell',.17,x=s*w*.806)
                b.box((s*w*.813,rear-.53,h+.285),(.339,.766,.103),'teak',.032)
            bench(b,0,aft+.543,h,1.957)
            if sport or flying:
                bench(b,0,rear-.4,h,1.86,-1)
            if not flying and not sport:
                canopy(b,1.268,aft+.239,rear-.07,h+.169,h+1.514,'canvas')
        if b.near and (flying or sport):
            b.body([(aft+.69,.175,h-.014,h+.103),(aft+1.619,.175,h-.016,h+.644)],
                   'shell',.13,x=-.932)
            for i in range(3):
                b.box((-.918,aft+.815+i*.279,h+.108+i*.193),(.427,.34,.234),'teak',.026)
    if b.detail:
        for s in SIDES:
            b.body([(length*.273,.251,h+.105,h+.329),
                    (length*.337,.331,h+.167,h+.417),
                    (length*.396,.264,h+.218,h+.391)],'vinyl',.24,x=.34*s)
            if b.near:b.box((s*.344,length*.331,h+.41),(.581,.038,.023),'paint',.007)


def sailing(b, racing):
    w=1.26 if racing else 1.49
    h=hull(b,10.26,w*2,'Regatta' if racing else 'Sloop')
    b.body([(-2.127,w*.702,h-.039,h+.581),(-1.756,w*.792,h-.027,h+.651),
            (.873,w*.746,h+.033,h+.606),(2.765,w*.455,h+.154,h+.268)],
            'shell',.22)
    b.body([(-2.185,w*.624,h+.241,h+.428),(-1.88,w*.832,h+.293,h+.48),
            (.673,w*.788,h+.262,h+.498),(2.512,w*.504,h+.196,h+.371)],'glass',.15)
    top=(14.67 if racing else 11.497)
    mast=.24
    b.tube([(0,mast,h+.111),(0,mast,top)],[.103,.057],'steel',9)
    b.tube([(0,mast,2.417),(0,-3.716,2.48)],.073,'steel',8)
    # Sails stay furled in their covers at the berth.
    b.body([(-3.77,.061,2.405,2.593),(-3.51,.151,2.386,2.769),
            (-2.814,.183,2.399,2.784),(-1.785,.149,2.401,2.767),
            (-.754,.18,2.385,2.823),(.108,.113,2.397,2.955)],'canvas',.32)
    b.tube([(0,4.889,h+.217),(0,mast+.019,top-.049)],[.068,.022],'ivory',7)
    if not b.detail:return
    b.tube([(0,-4.741,h+.096),(0,mast,top-.307)],.013,'steel',5)
    b.box((0,-2.126,h+.302),(.74,.092,.673),'teak',.033)
    b.box((0,-2.15,h+.391),(.623,.094,.343),'glass',.022)
    b.box((0,.923,h+.634),(.721,.716,.058),'steel',.022)
    b.box((0,.923,h+.674),(.642,.633,.041),'glass',.018)
    b.box((0,-.766,h+.649),(.682,.799,.049),'teak',.018)
    for s in SIDES:
        b.box((s*w*.67,-3.498,h+.221),(.42,2.311,.49),'shell',.066)
        b.box((s*w*.67,-3.498,h+.485),(.408,2.245,.071),'teak',.029)
        b.tube([(s*w*.868,-.108,h+.021),(s*1.031,mast,top*.481),
                (s*.744,mast,top*.715),(s*.058,mast,top-.439)],.014,'steel',5)
        for t,span in ((.481,1.055),(.715,.768)):
            b.tube([(s*.019,mast,top*t),(s*span,mast,top*t)],[.044,.023],'steel')
        if b.near:
            b.tube([(s*.135,mast,h+.603),(s*.094,mast,top-.237)],.011,'rope',5)
            b.tube([(s*w*.792,-.632,h),(s*.046,mast,top*.483)],.012,'steel',5)
            b.tube([(s*.063,mast,top*.461),(s*.141,-3.071,2.662)],.012,'rope',5)
            for i in (0,1,2,3):
                b.tube([(s*w*.833,-1.657+i*.758,h+.282),
                        (s*w*.682,-1.687+i*.758,h+.599)],.029,'shell')
    if b.near:
        for i in (-3.28,-2.53,-1.799,-.852,-.083):
            b.tube([(0,i,2.575),(0,i+.034,2.575)],.233,'ivory',9)
        b.tube([(0,-4.202,h-.03),(0,-4.18,h+.822)],.063,'steel')
        b.tube([(.32*cos(i*pi/9),-4.178,h+.853+.32*sin(i*pi/9)) for i in range(18)],
               .028,'steel',6,True)
        for angle in (0,pi*2/3,pi*4/3):
            b.tube([(.014*cos(angle),-4.178,h+.853+.014*sin(angle)),(.32*cos(angle),-4.178,h+.853+.32*sin(angle))],.018,'steel')
        b.tire(-w*.837,-4.39,h+.454,.267)
        b.tube([(0,mast,top-.012),(0,mast,top+.138)],.043,'red',8)



def tender(b):
    # Inflatable collar resting on the dry dock's upper shelf. Leave room
    # below the next beam and keep the original 6.2 m rack footprint.
    b.body([(-2.659,.816,.048,.354),(-1.3,1.176,0,.393),
            (1,1.06,0,.464),(2.2,.68,.161,.569),(2.816,.138,.31,.632)],'shell',.32)
    tube=[(1.195,-2.914,.461),(1.2,-2.549,.443),(1.206,.995,.459),
          (1.048,1.777,.485),(.617,2.428,.55),(.244,2.69,.591)]
    path=tube+[(-x,y,z) for x,y,z in reversed(tube)]
    rad=[.125,.291,.302,.303,.291,.29]
    b.tube(path,rad+rad[::-1],'shade',12)
    if not b.detail:return
    b.body([(-1.84,.756,.329,.51),(-1.546,.821,.356,.788),(-1.146,.799,.38,.54)],
           'vinyl',.17)
    b.box((0,.145,.598),(.824,.903,.476),'shell',.047)
    b.box((0,.416,.837),(.766,.256,.149),'glass',.065)
    b.box((0,-2.579,.561),(.559,.646,.667),'navy',.099)
    for s in SIDES:
        b.tube([(s*(x+.237),y,z+.147) for x,y,z in tube[1:-1]],.045,'paint',7)
        if b.near:
            for y in (-2.23,-1.23,-.23,.77):
                b.tube([(s*1.204,y,.451),(s*1.204,y+.072,.451)],.318,'trim',14)
            for i in range(3):
                y=-1.935+i*1.02
                b.tube([(s*1.204,y,.726),(s*1.203,y+.071,.832),
                        (s*1.199,y+.453,.841),(s*1.197,y+.526,.732)],.029,'rope')


def excursion(b):
    # Twin hulls and recessed boarding bay. Starboard access at local
    # y=-.15..2.55 must stay open for the original animated scene gangway.
    for s in SIDES:
        rings=[]
        for y,w,z,high in [(-8.75,.71,.265,1.52),(-8.203,.922,.016,1.58),
                           (-5.85,.967,0,1.608),(2.11,.972,.012,1.56),
                           (5.855,.926,.06,1.786),(7.247,.742,.106,1.977),
                           (8.19,.416,.382,2.114),(8.75,.044,.687,2.26)]:
            dx=2.464*s
            side=[(.059,z),(.68,z+.178),(.961,high-.794),(1,high-.49),
                  (.98,high-.41),(.966,high-.244),(.94,high)]
            rings.append([(dx+f*w,y,v) for f,v in side]+[(dx-f*w,y,v) for f,v in reversed(side)])
        b.skin(rings,lambda j,i: ['keel','paint','shell','stripe','paint','shell','ivory'][max(0,min(i,12-i))])
    b.body([(-8.274,3.193,1.102,1.583),(-7.396,3.335,1.021,1.641),
            (4.883,3.247,1.091,1.646),(6.314,3.12,1.208,1.712),
            (7.196,2.634,1.247,1.81)],'shell',.12)
    b.box((0,-.726,1.649),(5.744,13.964,.073),'teak',.024)
    b.body([(-6.479,2.88,3.37,3.806),(-4.33,3.036,3.39,3.894),
            (3.147,3.02,3.414,3.908),(4.81,2.6,3.458,3.84)],'shell',.075)
    # Backing boards sit a few centimetres behind the two 7.4 m sign meshes.
    for s in SIDES:
        b.box((s*2.983,-.8,4.087),(.152,7.598,1.57),'shell',.026)
        b.box((s*3.018,-.801,4.872),(.112,7.61,.092),'paint',.018)
        for y in (-6.044,-4.531,-2.288,-.239,2.673,3.807):
            if b.detail or y in (-6.044,3.807):
                b.tube([(s*2.873,y,1.593),(s*2.789,y,3.628)],.087,'shell',8)
        if b.detail:
            paths=([(-8,3.071),(-6,3.161),(-4.53,3.188),(-2.21,3.194),(-.249,3.191)],
                   [(2.63,3.201),(4.044,3.16),(5.84,3.007),(7.025,2.719),(7.166,1.86)])
            for segment in paths:
                p=[(s*x,y,2.513+.17*max(0,y-4)) for y,x in segment]
                b.rail(p,1.479,.036)
                b.tube([(x,y,z-.348) for x,y,z in p],.024,'steel')
            for y in (-4.78,4.134):
                b.tire(s*3.178,y,2.263,.328)
            if b.near:
                for y in (-6.02,-4.06,-2.21,.02,2.936,4.718):
                    b.tube([(s*3.131,y,1.616),(s*3.602,y,1.351)],.026,'rope')
                    b.tube([(s*3.602,y,z) for z in (.416,.551,1.24,1.383)],
                            [.069,.202,.187,.055],'fender',9)
    b.body([(-5.84,2.625,5.808,5.943),(-4.811,2.814,5.815,6.071),
            (1.619,2.811,5.795,6.032),(2.474,2.53,5.848,5.99)],'paint',.19)
    for s in SIDES:
        b.tube([(s*2.473,-5.496,3.715),(s*2.502,-5.436,5.921)],.075,'steel')
        b.tube([(s*2.54,1.835,3.718),(s*2.532,1.975,5.906)],.071,'steel')
        if b.detail:
            b.tube([(s*2.506,-1.883,3.759),(s*2.534,-1.838,5.927)],.059,'steel')
            b.rail([(s*2.601,2.214,4.804),(s*2.481,3.341,4.803),
                    (s*2.399,4.511,4.804)],3.728,.035)
    b.body([(1.02,1.625,3.842,4.884),(2.821,1.883,3.795,4.973),
            (4.147,1.433,3.781,4.821)],'shell',.116)
    b.body([(1.031,1.598,4.746,5.6),(2.899,1.766,4.856,5.669),
            (3.995,1.426,4.781,5.414)],'glass',.12)
    b.box((0,2.56,5.654),(3.543,3.253,.173),'shell',.076)
    if b.detail:
        b.tube([(-2.411,4.511,4.804),(2.411,4.511,4.804)],.036,'steel')
        b.tube([(-1.86,7.166,3.052),(1.86,7.166,3.052)],.036,'steel')
        b.tube([(0,3.32,5.682),(0,3.32,5.877),(0,3.32,6.104)],[.18,.32,.298],'shell',12)
        for s in SIDES:
            for i in range(5):
                y=-5.838+i*1.297
                x=s*1.33
                b.box((x,y,1.869),(1.849,.649,.433),'shell',.06)
                b.box((x,y-.241,2.203),(1.843,.16,.641),'canvas',.061)
                if i<4 and b.near:
                    bench(b,x,y+.31,3.876,1.941)
            if b.near:
                for i in range(3):
                    x=s*(.298+.541*i)
                    b.tube([(x,4.006,4.828),(x,3.968,5.629)],.04,'steel')
        b.rail([(-2.51,-5.824,4.778),(0,-5.835,4.782),(2.512,-5.832,4.779)],3.761,.033)


def run():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument('--output', type=Path)
    ap.add_argument('--audit', type=Path)
    ap.add_argument('--preview', type=Path)
    ap.add_argument('--models', nargs='*')
    ap.add_argument('--save', type=Path)
    args = ap.parse_args(sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else [])
    if not bpy.app.background or bpy.data.filepath:
        raise RuntimeError('Run in a fresh Blender background session.')
    for ob in list(bpy.context.scene.objects):
        bpy.data.objects.remove(ob, do_unlink=True)
    if args.audit:
        sys.path.insert(0,str(args.audit))
        import qa_check, review_shots
    models = {
        'Tender': tender, 'Excursion': excursion,
        'Sloop': lambda b: sailing(b,False), 'Regatta': lambda b: sailing(b,True),
        **{key: (lambda b,kind=key: yacht(b,kind)) for key in ('Flybridge','Sports','Runabout','Cabin','Fisher')},
        'Tour': lambda m: jet(m, False), 'Sport': lambda m: jet(m, True),
    }
    result = []
    audit = {}
    high = []
    for name,build in models.items():
        if args.models and name not in args.models:
            continue
        encoded = name.encode('ascii')
        item = struct.pack('<B', len(encoded))+encoded
        for lod in range(3):
            b = Form(lod)
            build(b)
            ob = b.finish_object(f"{name}_LOD{lod}")
            item += pack(ob)
            if args.audit:
                metrics = qa_check.run(objects=[ob.name], profile='game', uv=False, eps=.0002, tol=.005)
                audit[ob.name] = metrics
                print(f"{ob.name} {len(ob.data.loop_triangles)} triangles | " +
                      f"errors: {len(metrics['errors'])} warnings: {len(metrics['warnings'])}")
            if lod==0:
                high.append(ob)
            else:
                ob.hide_render=True
                ob.hide_set(True)
        result.append(item)
    if args.audit:
        location = (args.preview or Path('Temp/FleetReview')).resolve()
        location.mkdir(parents=True, exist_ok=True)
        (location/'audit.json').write_text(json.dumps(audit, indent=2),encoding='utf-8')
        if args.preview:
            bpy.context.scene.view_settings.view_transform = 'Standard'
            bpy.context.scene.view_settings.look = 'None'
            bpy.context.scene.display.render_aa='8'
            review_shots.DIRS['bow'] = (1,1,.47)
            review_shots.DIRS['aft'] = (1,-.74,.56)
            for ob in high:
                review_shots.run(objects=[ob.name],mode='material',views=['aft','bow','right','top'],
                                 res=496, out=str(location/(ob.name+'.png')))
                review_shots.run(objects=[ob.name],mode='wire',views=['aft'],
                                 res=496, out=str(location/(ob.name+'_wire.png')))
    if args.save:
        bpy.ops.wm.save_as_mainfile(filepath=str(args.save.resolve()),copy=True)
    if args.output:
        if args.models:
            raise RuntimeError("Export requires the whole collection")
        if any(not entry['pass'] for entry in audit.values()):
            raise RuntimeError("Inspect the mesh audit before export")
        args.output.parent.mkdir(exist_ok=True, parents=True)
        args.output.write_bytes(b'SAL3'+struct.pack('<I', len(result))+b''.join(result))


if __name__ == '__main__':
    run()
