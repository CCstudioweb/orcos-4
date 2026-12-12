"""Build the parked cars for Salou. Run with Blender 5.2 --background --factory-startup
--python Tools/Modeling/generate_salou_cars.py -- [--audit path_to_qa_scripts].
The seven designs use one finish atlas carried entirely by vertex data. Metres, +Z
forward in the game. Both detail levels have identical pivots and contact heights.
"""
import argparse, struct, json
import math
from math import sin, cos, pi, sqrt
from pathlib import Path
import sys
import bpy
import bmesh
from mathutils import Vector

# Each swatch is (sRGB colour, surface). Surface 1 is modulated by the car's
# existing paint in Unity, 2 has directional window highlights, 3 is polished
# metal and 4 is used for reflectors. No image, decal or material per part.
PAINT = (0xffffff, 1)
SHADE = (0xacb2b7, 1)
LIP = (0x666e77, 1)
SEAL = (0x101822, 0)
TIRE = (0x22262a, 0)
WALL = (0x35383c, 0)
DARK = (0x323d49, 0)
WINDOW = (0x193449, 2)
SILVER = (0xc1ccd2, 3)
BRIGHT = (0xeff4f4, 3)
ALLOY = (0x697988, 3)
RUBY = (0x9b1424, 4)
RED = (0xfe3e2d, 4)
AMBER = (0xff9827, 4)
LAMP = (0xe8f5ff, 4)
WHITE = (0xeff1e9, 0)
BLUE = (0x133f92, 0)
NAVY = (0x15344a, 0)
TEAL = (0x2ba6b7, 0)
ROOF = (0x253448, 3)


class Shell:
    """Small lofting helpers. Every shell is surfaced once then mirrored.
    Normals are solved on the completed shells, including the mirrored side."""
    def __init__(self, low):
        self.low = low
        self.v, self.f, self.tints = [], [], []

    def poly(self, indices, tint):
        self.f.append(tuple(indices))
        self.tints.append(tint)

    def loft(self, loops, tints, *, caps=None, cyclic=False):
        loops = list(loops)
        count = len(loops[0])
        base = len(self.v)
        for row in loops:
            assert len(row) == count
            self.v.extend((x, -z, y) for x, y, z in row)
        for i in range(len(loops) if cyclic else len(loops)-1):
            a = base + count*i
            b = base + count*((i+1) % len(loops))
            for j in range(count):
                k = (j+1) % count
                tint = tints(i,j) if callable(tints) else tints
                self.poly([a+j, a+k, b+k, b+j], tint)
        if caps:
            self.poly(reversed(range(base,base+count)), caps[0])
            end = base + (len(loops)-1)*count
            self.poly(range(end,end+count), caps[1])

    def prism(self, outline, depth, tint, inner=None):
        d = Vector(depth)
        self.loft([outline, [Vector(v)+d for v in outline]], inner or tint, caps=(inner or tint, tint))

    def bar(self, start, end, size, tint):
        u, v = Vector(start), Vector(end)
        along = (v-u).normalized()
        a = along.cross(Vector((0,1,0) if abs(along.y)<.9 else (0,0,1))).normalized()
        b = a.cross(along)
        a *= size[0]*.5
        b *= size[1]*.5
        self.loft([[p-a-b,p-a+b,p+a+b,p+a-b] for p in (u,v)], tint, caps=(tint,tint))

    def block(self, x, y, z, w, h, length, tint, radius=0., shade=None):
        wx, hy, dz = w*.5, h*.5, length*.5
        k = min(radius,wx*.92,hy*.92)
        outline = [(wx,-hy), (wx,hy), (-wx,hy), (-wx,-hy)]
        if k and not self.low:
            outline = [(wx,-hy+k),(wx,hy-k),(wx-k,hy),(-wx+k,hy),
                       (-wx,hy-k),(-wx,-hy+k),(-wx+k,-hy),(wx-k,-hy)]
        self.prism([(x+a,y+b,z-dz) for a,b in outline],(0,0,length),tint,shade)

    def make_object(self, name, material):
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata(self.v, [], self.f)
        mesh.materials.append(material)
        mesh.update()
        uv = mesh.uv_layers.new(name="Finish")
        data = mesh.color_attributes.new(name="Lacquer",type="BYTE_COLOR",domain="CORNER")
        # Assign one small non-overlapping island per face. UV.x stores the
        # material family in fifths; colours are carried separately.
        families = [0]*5
        for p,(colour,family) in zip(mesh.polygons,self.tints):
            k = families[family]
            families[family] += 1
            color = tuple(((colour>>s)&255)/255 for s in (16,8,0)) + (1.,)
            for i, index in enumerate(p.loop_indices):
                a = 2*pi*i/p.loop_total
                uv.data[index].uv = ((family+(k%32+.5+.39*cos(a))/32)/5,
                                     (k//32+.427+.391*sin(a))/128)
                data.data[index].color_srgb = color
        assert max(families) < 4096
        bm = bmesh.new()
        bm.from_mesh(mesh)
        bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
        # Smooth the rolled sheet metal, glass and tyres. Trim and panel breaks
        # keep hard normals. Triangulate only after solving the curved surfaces.
        for f in bm.faces:
            f.smooth = True
        for e in bm.edges:
            e.smooth = e.is_manifold and e.calc_face_angle(0.) < math.radians(38)
        bmesh.ops.triangulate(bm,faces=list(bm.faces),quad_method="BEAUTY",ngon_method="BEAUTY")
        bm.to_mesh(mesh)
        bm.free()
        mesh.update()
        obj = bpy.data.objects.new(name,mesh)
        bpy.context.collection.objects.link(obj)
        return obj


class Car(Shell):
    def __init__(self, model, low):
        super().__init__(low)
        self.model = model
        self.van = model in ("Service","Cargo","Flatbed")
        self.utility = model=="Crossover"
        self.tray = model=="Flatbed"
        self.sport = model=="Sport"
        # Body width excludes mirrors. Axle positions, roof and overhangs vary
        # across the city car, hatchback, crossover, fastback and service vans.
        length, width, self.height, self.r, self.belt, self.rear, self.front = {
            "City":       (3.18, 1.59, 1.49, .292, .916, -1.005, 1.022),
            "Hatch":      (3.92, 1.68, 1.48, .315, .956, -1.224, 1.258),
            "Crossover":  (3.38, 1.65, 1.52, .314, .965, -1.013, 1.041),
            "Sport":      (3.71, 1.68, 1.41, .306, .899, -1.145, 1.185),
            "Service":    (4.22, 1.94, 2.04, .341, 1.136,-1.356, 1.343),
            "Cargo":      (4.09, 1.77, 2.05, .331, 1.115,-1.318, 1.354),
            "Flatbed":    (4.94, 1.96, 2.05, .350, 1.121,-1.611, 1.691),
        }[model]
        self.z = length/2
        self.x = width/2
        self.skirt = .209 if self.van else .187 if self.utility else .151
        # Rear waist, rear header, front header, front waist, B-pillar.
        self.sides = {
            "City":      (-1.44,-1.083, .25, 1.036,-.474),
            "Hatch":     (-1.74,-1.269, .35, 1.139,-.394),
            "Crossover": (-1.57,-1.279, .37, 1.055,-.408),
            "Sport":     (-1.61,-.870,  .27, 1.163,-.411),
            "Service":   (-2.03,-1.947, .908,1.695,-.171),
            "Cargo":     (-1.96,-1.892, .794,1.623,-.307),
            "Flatbed":   ( .525, .582, 1.504,2.185, .673),
        }[model]
        self.roof = ROOF if model in ("Crossover","Sport") else PAINT

    def shape(self, z):
        # The shoulders taper around the lamps and fall off at the nose.
        a = max(0.,(abs(z)-self.z+.38)/.38)
        p = max(0.,(z-self.sides[3])/(self.z-self.sides[3]))
        x = self.x*(1-.097*a*a)
        y = self.belt - (.076 if self.van else .105)*p**1.4
        if self.tray and z<.44:
            y = .802
        return x, y

    def body(self):
        dz = self.z
        depth = self.skirt
        stations = [(-dz,depth+.065), (-dz+.099,depth+.012)]
        # Open arches are lofted into the sill, including a dark wheel well.
        for i,axle in enumerate((self.rear,self.front)):
            if i:
                stations.extend([(.31 if self.tray else 0.,depth)])
                if self.tray:
                    stations.extend([(.43,depth),(.50,depth)])
            radius = self.r+.042
            stations.append((axle-radius-.029,depth))
            n = 6 if self.low else 12
            for j in range(n+1):
                a = j*pi/n
                stations.append((axle-cos(a)*radius,self.r+sin(a)*radius))
            stations.append((axle+radius+.029,depth))
        stations.extend([(dz-.112,depth+.014),(dz,depth+.059)])
        sections = []
        for z, base in stations:
            w, h = self.shape(z)
            side = [(.64*w,depth-.008),(.64*w,base+.005),(.981*w,base),
                    (w,base+.036),(.993*w,h-.125),(.936*w,h-.018),(.81*w,h+.011)]
            if self.low:
                side = [(.63*w,depth-.008),(.63*w,base+.005), (w,base), (.985*w,h-.076),(.889*w,h)]
            row = [(x,y,z) for x,y in side]+[(0,h+.033,z)]
            row += [(-x,y,z) for x,y in reversed(side)]
            sections.append(row)
        def paint(i,j):
            j=min(j,len(row)-2-j) if j+1<len(row) else -1
            if j<0: return SEAL
            if self.low:
                return SEAL if j<2 else PAINT
            if j<2: return SEAL
            if j==2: return DARK if self.van or self.utility else SHADE
            return PAINT
        self.loft(sections,paint,caps=(PAINT,PAINT))

    def wheel(self, side, axle):
        r, w = self.r, self.x
        n = 12 if self.low else 24
        # Sidewall, bevelled tread, recessed brake disc and diamond-cut rim.
        def ring(z, a, scale):
            return ((w+z)*side, r+r*scale*sin(a), axle+r*scale*cos(a))
        profile = [(-.195,.91),(-.176,1.),(-.048,1.),(-.021,.975),(-.013,.89),
                   (-.017,.734),(-.009,.692),(-.008,.628),(-.067,.602),(-.069,.477)]
        tints = [WALL,TIRE,TIRE,WALL,TIRE,WALL,SILVER,ALLOY,SEAL]
        if self.low:
            profile = [(-.38,1.),(-.023,1.),(-.021,.630)]
            tints = [TIRE,TIRE]
        rows = [[ring(z, 2*pi*i/n,scale) for i in range(n)] for z,scale in profile]
        self.loft(rows,lambda i,j:tints[i],caps=(SEAL,ALLOY if self.low else DARK))
        if self.low:
            return
        spokes = 5 if self.sport or self.utility else 6
        for i in range(spokes):
            a = i*2*pi/spokes
            slope = .21 if self.sport else .085
            shape = [(a-.24,.13),(a-.132+slope,.664),(a+.055+slope,.68),(a+.235,.146)]
            self.prism([ring(-.044,angle,radius) for angle,radius in shape],
                       (.035*side,0,0), BRIGHT, ALLOY)
        self.loft([[ring(z, i*2*pi/12,q) for i in range(12)]
                   for z,q in ((-.075,.221),(-.005,.217),(.004,.139))],
                  lambda i,j: [ALLOY,SILVER][i],caps=(DARK,DARK))

    def build(self):
        self.body()
        self.cabin()
        self.trim()
        self.ends()
        for side in (-1,1):
            self.wheel(side,self.rear)
            self.wheel(side,self.front)
        if self.tray:
            self.flatbed()

    def cab_profile(self,k):
        rear, left, right, front, _ = self.sides
        width = self.x*((.968-.081*k) if self.van else (.938-.188*k))
        y = self.belt + k*(self.height-self.belt-.06)
        return width, y, rear+(left-rear)*k, front+(right-front)*k

    def cabin(self):
        rear, left, right, front, center = self.sides
        van = self.van
        rear_pane = not (van and self.model=="Cargo")
        levels = [-.167,.067,.944,1.005] if self.low else [-.158,.032,.066,.094,.918,.95,1.,1.054]
        rows = []
        # The window bands are part of the shell. The dark B-pillars and the
        # rubber strips separate the glass from the painted roof and wheel arch.
        for k in levels:
            u = min(1.,max(0.,k))
            x, y, back, nose = self.cab_profile(u)
            y = self.belt + k*(self.height-self.belt-.06)
            if k<0:
                x *= .953
            if k>1:
                x -= .061
                back += .045
                nose -= .044
            edges = [(back+.054,PAINT)]
            if not self.tray:
                edges += [(back+(.143 if van else .179), PAINT if van else WINDOW),
                          (center-.069,SEAL),(center+.052, WINDOW)]
            edges += [(nose-.125,PAINT),(nose-.064,PAINT)]
            # Keep each edge in the same order, including the small rear
            # quarter-light on compact cars at the top of the roof.
            pane = [(x,y,z) for z,_ in edges]
            side = [c for z,c in edges[:-1]]
            if self.tray:
                side[0] = WINDOW
            def span(z, end):
                return [(w*x,y,z+end*bow) for w,bow in
                        ((.951,.023),(.831,.050),(0.,.079),(-.831,.050),(-.951,.023))]
            aft = WINDOW if rear_pane else PAINT
            if self.tray: aft = SEAL
            rows.append(pane + span(nose,1) + [(-x,y,z) for z,_ in reversed(edges)] + list(reversed(span(back,-1))))
            window = (side + [PAINT,SEAL,WINDOW,WINDOW,SEAL,PAINT] + list(reversed(side))
                      + [PAINT,SEAL,aft,aft,SEAL,PAINT])
        def cabin_paint(i,j):
            c=window[j]
            if self.low:
                return c if i==1 else self.roof if i==2 else PAINT
            if i>=5: return self.roof
            if c==PAINT: return PAINT
            return [PAINT, SILVER if not van else SEAL, SEAL, c, SEAL][i]
        self.loft(rows, cabin_paint, caps=(SEAL,self.roof))

    def trim(self):
        rear, left, right, front, center = self.sides
        van, w, h = self.van, self.x, self.belt
        x, y, back, nose = self.cab_profile(.19)
        for side in (-1,1):
            # Stem, shaped mirror housing, glass backing.
            mx, my, mz = side*(x+.124),y+.033,nose-.265
            mw = .211 if van else .184
            mh = .194 if van else .116
            self.block(side*(x+.034),my-.055,mz-.008,.151,.055,.070,SEAL)
            self.block(mx,my,mz,mw,mh,.109,SEAL if van else PAINT,.036)
            if self.low:
                continue
            self.block(mx,my,mz-.056,mw-.02,mh-.021,.014,ALLOY,.021)
            self.block(mx,my,mz-.065,mw-.042,mh-.038,.007,SILVER,.013)
            self.block(mx,my-.02,mz+.054,mw-.044,.014,.009,LAMP)
            # Deep sills and seams, with the bottom trailing into the rear arch.
            f = self.front-self.r-.075
            b = self.rear+self.r+.075
            if self.tray: b=.56
            self.block(side*(w-.027),self.skirt+.054,(f+b)/2,.072,.118,f-b,
                       DARK if self.utility or van else SHADE,.026)
            if self.utility:
                self.block(w*side,self.skirt+.068,(f+b)/2,.026,.023,f-b-.07,SILVER)
            if self.tray:
                seams=[.627, f-.013]
            elif van:
                seams=[b+.029,center,f-.021]
            else:
                seams=[center,f-.014]
                # The rear shut line curves above the wheel opening.
                self.bar((side*(w*.993+.0075),self.r*2+.047,self.rear-.04),
                         (side*(w*.989+.0075),h-.136,self.rear-.059),(.013,.014),LIP)
                self.bar((side*(w*.99+.0075),h-.136,self.rear-.059),
                         (side*(w*.93+.0075),h-.019,self.rear-.082),(.013,.014),LIP)
                self.bar((side*(w*.992+.0075),self.r*2+.043,self.rear-.046),
                         (side*(w*.989+.0075),self.r*2+.009,self.rear+.181),(.012,.012),LIP)
            for z in seams:
                # The seam tracks the slight undercut at the belt and sill.
                self.bar((side*(w*.996),self.skirt+.113,z),(side*(w*.991),h-.128,z),(.011,.013),LIP)
                self.bar((side*(w*.99),h-.129,z),(side*(w*.929),h-.016,z),(.011,.013),LIP)
            positions=[.79] if self.tray else [center+.168, b+.19 if van else self.rear+.124]
            for z in positions:
                self.block((w*.993)*side,h-.148,z,.029,.052,.187,DARK,.015)
                self.block((w+.012)*side,h-.143,z,.032,.031,.160,
                           SEAL if van else SILVER,.008)
            if self.utility:
                rx = side*(w*.684)
                self.block(rx,self.height-.039,left+.166,.077,.081,.19,DARK,.014)
                self.block(rx,self.height-.039,right-.151,.077,.081,.19,DARK,.014)
                self.block(rx,self.height+.009,(left+right)*.5,.064,.043,right-left-.213,SILVER,.012)
            if van and not self.tray:
                # Livery on service vans. Both colours run along the sliding
                # door guides, under the window seam rather than over the glass.
                top = h-.245
                self.block(side*(w-.008), top, -.83,.025,.113,1.782,NAVY)
                self.block(side*(w-.008), top-.087, -.83,.024,.026,1.76,TEAL)
                sx,sy,sz,_=self.cab_profile(.44)
                for k,offset in enumerate((.12,.0,-.12)):
                    p=side*(sx+.001)
                    self.bar((p,sy-.137,sz+.402+offset),
                             (side*(sx-.043),sy+.238,sz+.712+offset),
                             (.071,.031), [NAVY,TEAL,NAVY][k])
        if self.low:
            return
        if not self.van and self.model!="City":
            self.block(0,self.height-.055,left-.004,w*1.52,.058,.176,self.roof,.022)
        # Windscreen blades follow the curvature of the dash and front glass.
        x, y, back, nose = self.cab_profile(.126)
        for sign in (-1,1):
            self.bar((.042*sign,y,nose+.081),
                     (.704*x*sign,y+.025,nose+.060-.025*(front-right)/(self.height-h-.06)),
                     (.021,.021),SEAL)
        if self.van and not self.tray:
            top = self.height-.08
            self.bar((0,h+.033,rear-.082),(0,top,left-.082),(.018,.014),DARK)
            self.block(.159,h-.158,-self.z,.216,.062,.047,SEAL,.013)

    def grille(self):
        dz, w = self.z, self.x
        y = self.belt-(.338 if self.van else .297)
        a = .422 if self.van else .342
        # Contoured central grille and dark lower intake with splitters.
        outline = [(-a,y+.075,dz-.006),(a,y+.075,dz-.006),(a-.064,y-.078,dz-.006),
                   (-a+.064,y-.078,dz-.006)]
        self.prism(outline,(0,0,.022),SEAL)
        self.block(0,self.skirt+.155,dz+.004,1.27*w,.153,.045,SEAL,.051)
        if self.low:
            return
        for sign in (-1,1):
            self.block(.713*sign*w,self.skirt+.173,dz,.16,.11,.044,DARK,.027)
            self.block(.716*sign*w,self.skirt+.188,dz+.024,.106,.022,.017,LAMP)
        for k in (-1,0,1):
            self.block(0,y+k*.039,dz+.018,.53+.034*k,.014,.012,ALLOY if k!=1 else SILVER)
        # Original enamel lozenge badge, repeated on the hatch.
        for sign in (-1,1):
            by = y if sign==1 else self.belt-.173
            self.block(0,by,sign*(dz+.025),.113,.065,.022,SILVER,.028)
            self.block(0,by,sign*(dz+.039),.082,.031,.012,NAVY,.013)

    def plate(self, sign):
        y = self.skirt+.29 if sign==1 else self.belt-.315
        if self.van and sign==1: y+=.046
        if self.tray and sign==-1: y=.464
        z = self.z*sign
        self.block(0,y,z+.023*sign,.565,.146,.069,SEAL,.019)
        self.block(0,y,z+.059*sign,.518,.111,.011,WHITE,.009)
        if self.low:
            return
        self.block(-.23*sign,y,z+.066*sign,.044,.102,.008,BLUE)
        # Fictional number plates, built from narrow dark strokes. No texture.
        patterns={"City":"3725","Hatch":"9710","Sport":"1283","Crossover":"2503",
                  "Flatbed":"7813","Cargo":"2570","Service":"3901"}
        for k,c in enumerate(patterns[self.model]+"SLU"):
            mask = dict(zip("0123456789SLU",[63,6,91,79,102,109,125,7,127,111,109,56,62]))[c]
            x = (-.164+k*.055+(.043 if k>=4 else 0))*sign
            for b,(dx,dy) in enumerate(((0,.033),(.015,.016),(.015,-.016),(0,-.033),
                                        (-.015,-.016),(-.015,.016),(0.,0.))):
                if mask & 1<<b:
                    upright = dx!=0
                    a=.0047 if upright else .0194
                    h=.0118 if upright else .0046
                    # Flush number-plate print: only the visible side is needed.
                    j=len(self.v)
                    self.v.extend([(x+sx*sign*a+dx*sign,-z-.067*sign,y+dy+sy*h)
                                   for sx,sy in ((-1,-1),(1,-1),(1,1),(-1,1))])
                    self.poly(range(j,j+4), SEAL)

    def ends(self):
        self.grille()
        for sign in (-1,1):
            self.plate(sign)
            z = self.z*sign
            self.block(0,self.skirt+.09,z-.012*sign,1.751*self.x,.108,.094,DARK,.04)
            for s in (-1,1):
                y = self.belt-(.297 if sign==1 else .141)
                if self.tray and sign==-1: y=.561
                x = self.x*s*.667
                w = self.x*(.427 if sign==1 else .494)
                h = .162 if self.van or self.utility else .127
                # Raised bezels with inset running lights, warm indicators
                # and a return lens wrapping onto the front and rear wings.
                self.block(x,y,z,w+.021,h+.026,.043,SEAL,.036)
                self.block(x,y,z+.017*sign,w,h,.027,ALLOY if sign==1 else RUBY,.031)
                if self.low:
                    self.block(x,y,z+.03*sign,w*.86,h*.56,.019,LAMP if sign==1 else RED)
                    continue
                self.block(x,y+.027,z+.034*sign,w*.88,.028,.012,LAMP if sign==1 else RED)
                self.block(x-.06*s,y-.019,z+.035*sign,w*.418,.035,.015,LAMP if sign==1 else RED)
                self.block(x+.097*s,y-.016,z+.035*sign,.065,.031,.018,AMBER if sign==1 else LAMP)
                self.bar((s*(self.x*.85),y+.011,z+.018*sign),
                         (s*(self.x*.988),y+.036,z-.226*sign),
                         (.074,.058),ALLOY if sign==1 else RUBY)
                if sign==-1:
                    self.block(x*.9,self.skirt+.127,z-.007,.146,.038,.057,RED,.008)
        if not self.low and not self.tray:
            self.block(0,self.height-.096,self.sides[1]-.051,.369,.028,.098,RED,.011)

    def flatbed(self):
        # Aluminium drop-sides, recesses, latches and a ribbed load floor.
        w = self.x
        back = -self.z
        self.block(0,.847,-1,1.92*w,.108,2.911,ALLOY)
        self.block(0,1.051,back+.036,1.92*w,.369,.083,SILVER)
        self.block(0,1.078,.419,1.92*w,.441,.08,DARK)
        for side in (-1,1):
            self.block(.944*w*side,1.053,-.951,.067,.373,2.932,SILVER)
            if self.low:
                continue
            for k in range(3):
                self.block(.987*w*side,.951+.096*k,-.976,.037,.018,2.88,ALLOY)
            for z in (-2.345,.271):
                self.block(w*side,1.038,z,.082,.362,.077,DARK,.012)
                self.block((w+.042)*side,1.123,z,.025,.135,.039,SILVER)
        if not self.low:
            for k in range(-5,6):
                self.block(k*.143,.913,-.997,.059,.046,2.708,DARK,.008)


def generate():
    for obj in tuple(bpy.context.scene.objects):
        bpy.data.objects.remove(obj,do_unlink=True)
    material = bpy.data.materials.new("M_AutoFinish")
    objects = []
    for model in ["City","Sport","Crossover","Hatch","Service","Cargo","Flatbed"]:
        for low in (False,True):
            car=Car(model,low)
            car.build()
            obj=car.make_object(model+("_Far" if low else "_Near"),material)
            objects.append(obj)
            print(obj.name,len(obj.data.polygons),"triangles")
    bpy.context.view_layer.update()
    return objects


def pack(obj):
    mesh=obj.data
    attr=mesh.color_attributes['Lacquer'].data
    codes=(0,1,3,2,8)
    vertices,indices,stream={},[],bytearray()
    for tri in mesh.polygons:
        assert len(tri.loop_indices)==3
        for i in tri.loop_indices:
            corner=mesh.loops[i]
            p=mesh.vertices[corner.vertex_index].co
            n=mesh.corner_normals[i].vector
            code=codes[int(mesh.uv_layers[0].data[i].uv.x*5)]
            rgb=tuple(round(c*255) for c in attr[i].color_srgb[:3])
            key=(corner.vertex_index,code,rgb,tuple(round(x,4) for x in n))
            if key not in vertices:
                vertices[key]=len(vertices)
                stream+=struct.pack('<6f4B',p.x,p.z,-p.y,n.x,n.z,-n.y,*rgb,code)
            indices.append(vertices[key])
    assert len(vertices)<65535
    return struct.pack('<2I',len(vertices),len(indices))+stream+struct.pack(f'<{len(indices)}H',*indices)


def main():
    parser=argparse.ArgumentParser()
    parser.add_argument('--output',type=Path,default=Path('Assets/Resources/SalouRoad.saloufleet'))
    parser.add_argument('--audit',type=Path)
    parser.add_argument('--review',action='store_true')
    args=parser.parse_args(sys.argv[sys.argv.index('--')+1:])
    if args.audit:
        sys.path.insert(0,str(args.audit))
        import qa_check,review_shots
    target=Path('Temp/RoadLab').resolve();target.mkdir(parents=True,exist_ok=True)
    objects=generate()
    contents=bytearray(b'SAL2'+struct.pack('<I',len(objects)//2))
    qa={}
    for i,obj in enumerate(objects):
        if i%2==0:
            name=obj.name.split('_')[0].encode('ascii')
            contents+=struct.pack('<B',len(name))+name
        contents+=pack(obj)
        if args.audit:
            q=qa_check.run(objects=[obj.name],profile='game',eps=.0002,tol=.005)
            qa[obj.name]=q
            print(obj.name,q['pass'],q['errors'][:3],q['warnings'][:3])
    if args.audit:
        (target/'Inspection.json').write_text(json.dumps(qa,indent=2))
        if args.review:
            for i,obj in enumerate(objects[::2]):
                obj.location.x=(i%3)*3.3;obj.location.y=(i//3)*6
            bpy.context.view_layer.update()
            for mode in ('random','wire'):
                review_shots.run(objects=[o.name for o in objects[::2]],mode=mode,res=896,
                  views=['three_quarter','back'],out=str(target/('Road_'+mode+'.png')))
        if any(not q['pass'] for q in qa.values()):
            raise RuntimeError('Check the model audit')
    args.output.parent.mkdir(exist_ok=True,parents=True)
    args.output.write_bytes(contents)

if __name__=='__main__':main()
