"""Original armored reactor assembly: frame, pressure jackets and connected plumbing."""
import math
import building_study_common as k


def ring(name, center, outer, inner, z0, z1, tint='frame', sides=12):
    x,y=center
    verts=[(x+r*math.cos(i*math.tau/sides),y+r*math.sin(i*math.tau/sides),z)
           for r,z in ((outer,z0),(outer,z1),(inner,z0),(inner,z1)) for i in range(sides)]
    faces=[]
    for i in range(sides):
        j=(i+1)%sides
        faces.extend([(i,j,j+sides,i+sides),(2*sides+j,2*sides+i,3*sides+i,3*sides+j),
                      (i+sides,j+sides,3*sides+j,3*sides+i),(j,i,2*sides+i,2*sides+j)])
    return k.mesh(name,verts,faces,tint)


def curved_pipe(name, points, radius=.12, sides=10):
    """One swept tube with shared junction rings, not disconnected rod caps."""
    from mathutils import Vector
    points=[Vector(p) for p in points]
    verts=[]
    normal=None
    for i,p in enumerate(points):
        tangent=(points[min(i+1,len(points)-1)]-points[max(i-1,0)]).normalized()
        # Parallel transport prevents the ring from flipping at a vertical bend,
        # which would twist a long segment into an hourglass.
        if normal is None:
            axis=min((Vector((1,0,0)),Vector((0,1,0)),Vector((0,0,1))),key=lambda a:abs(a.dot(tangent)))
            normal=tangent.cross(axis).normalized()
        else:normal=(normal-tangent*normal.dot(tangent)).normalized()
        binormal=tangent.cross(normal).normalized()
        verts.extend(tuple(p+radius*(normal*math.cos(j*math.tau/sides)+binormal*math.sin(j*math.tau/sides))) for j in range(sides))
    faces=[tuple(reversed(range(sides))),tuple(range((len(points)-1)*sides,len(points)*sides))]
    for i in range(len(points)-1):
        faces.extend((i*sides+j,i*sides+(j+1)%sides,(i+1)*sides+(j+1)%sides,(i+1)*sides+j) for j in range(sides))
    obj=k.mesh(name,verts,faces,'dark')
    for poly in obj.data.polygons: poly.use_smooth=len(poly.vertices)==4
    return obj


def build():
    k.asset('power_plant')
    k.box('Foundation',(0,0,.12),(3.5,3.25,.24),'dark',0)
    k.shell('Machine_chassis',(3.30,3.10,.18),(3.10,2.90,.20),.24,1.54,'dark')
    k.shell('Deck_rim',(3.25,3.0,.20),(3.22,2.97,.20),1.54,1.72,'frame')
    k.shell('Deck_plate',(3.08,2.83,.20),(3.08,2.83,.20),1.72,1.80,'roof',bevel=.02)
    # Separate bolted service armor, with the machinery visible in recesses.
    for sx in (-1,1):
        k.box('Side_panel',(sx*1.58,.17,.94),(.10,1.95,1.04),'olive',.045)
        k.box('Radiator_recess',(sx*1.64,.20,.96),(.05,1.28,.75),'dark',.025)
        for j in range(6):
            k.box('Radiator_fin',(sx*1.676,-.31+j*.20,.96),(.05,.078,.63),'steel',.006)
        for sy in (-1,1):
            k.shell('Corner_casting',(.43,.43,.08),(.29,.29,.055),.25,1.57,'frame',(sx*1.43,sy*1.29),.02)
            k.box('Corner_cap',(sx*1.43,sy*1.29,1.51),(.35,.35,.18),'roof',.03)
            k.box('Anchor_foot',(sx*1.45,sy*1.32,.34),(.46,.44,.22),'steel',.025)
            k.rod('Anchor_bolt',(sx*1.45,sy*1.32,.455),(sx*1.45,sy*1.32,.51),.055,'dark',6)
    k.box('Control_housing',(-.61,-1.49,1.04),(.84,.28,1.15),'olive',.06)
    k.box('Control_recess',(-.61,-1.642,1.10),(.59,.035,.78),'dark',.025)
    k.box('Status_screen',(-.61,-1.669,1.28),(.35,.018,.23),'glass',.018)
    k.box('Screen_trace',(-.61,-1.683,1.28),(.26,.012,.04),'cyan',0,True)
    for x in (-.75,-.57,-.39): k.rod('Switch',(x,-1.69,.91),(x,-1.73,.91),.04,'steel',8)
    k.box('Hazard_hatch',(.36,-1.50,.98),(.86,.16,.98),'roof',.035)
    k.box('Hazard_hatch_inset',(.36,-1.592,1.02),(.68,.035,.68),'dark',.018)
    k.mesh('Warning',[(.12,-1.617,.80),(.60,-1.617,.80),(.36,-1.617,1.22)],[(0,1,2)],'yellow')
    k.box('Warning_mark',(.36,-1.63,1.01),(.043,.012,.15),'dark',0)
    k.box('Warning_dot',(.36,-1.63,.855),(.043,.012,.034),'dark',0)
    for x in (-.02,.74):
        for z in (.62,1.39): k.rod('Hatch_fastener',(x,-1.59,z),(x,-1.626,z),.033,'steel',6)
    k.box('Hazard_lintel',(0,-1.49,1.65),(2.38,.16,.14),'yellow',.014)
    for x in (-1.0,-.73,-.46,-.19,.08,.35,.62,.89):
        k.mesh('Hazard_stripe',[(x,-1.581,1.586),(x+.11,-1.581,1.586),(x+.18,-1.581,1.714),(x+.07,-1.581,1.714)],[(0,1,2,3)],'dark')
    k.box('Rear_access',(0,1.47,.98),(1.72,.12,1.13),'olive',.035)
    for z in (.63,.82,1.01,1.20): k.box('Rear_louver',(0,1.545,z),(1.35,.08,.08),'dark',.006)
    k.box('Rear_latch',(.67,1.56,.99),(.07,.08,.30),'steel',.014)
    # Paired pressure vessels: opaque glass, contained light, continuous load path.
    for side in (-1,1):
        x=side*.78; y=.22
        k.rod('Reactor_plinth',(x,y,1.79),(x,y,1.99),.69,'dark',12)
        k.rod('Pressure_jacket',(x,y,1.98),(x,y,4.24),.49,'glass',16)
        for angle in (35,145,215,325):
            a=math.radians(angle); dx,dy=math.cos(a),math.sin(a)
            k.rod('Core_light',(x+dx*.496,y+dy*.496,2.20),(x+dx*.496,y+dy*.496,4.02),.035,'cyan',6,True)
        for z in (2.08,4.14):
            ring('Pressure_flange',(x,y),.65,.43,z-.11,z+.11,'roof')
            ring('Flange_dark_lip',(x,y),.67,.43,z-.16,z-.10,'dark')
            for a in range(0,360,60):
                dx,dy=math.cos(math.radians(a)),math.sin(math.radians(a))
                k.rod('Flange_bolt',(x+dx*.575,y+dy*.575,z+.112),(x+dx*.575,y+dy*.575,z+.163),.036,'steel',6)
        # Four heavy rails connect both collars and visually protect the core.
        for a in (0,90,180,270):
            dx,dy=math.cos(math.radians(a)),math.sin(math.radians(a))
            rail=k.box('Reactor_cage_rail',(x+dx*.515,y+dy*.515,3.10),(.16,.14,1.94),'frame',.02)
            rail.rotation_euler.z=math.radians(a)
        ring('Waist_brace',(x,y),.55,.46,3.02,3.13,'dark')
        ring('Steam_neck',(x,y),.415,.319,4.23,4.64,'frame')
        for a in range(0,360,60):
            dx,dy=math.cos(math.radians(a)),math.sin(math.radians(a))
            p=k.box('Neck_vent',(x+dx*.411,y+dy*.411,4.42),(.11,.035,.14),'dark',0)
            p.rotation_euler.z=math.radians(a)-math.pi/2
        ring('Steam_cowl',(x,y),.50,.32,4.62,4.89,'steel')
        k.rod('Steam_throat',(x,y,4.62),(x,y,4.63),.319,'dark',12)
        ring('Cowl_rim',(x,y),.52,.31,4.85,4.90,'frame')
        # Upper end penetrates a solid flange on the jacket; lower end enters deck.
        # Keep the pipe in the radial XZ plane so the mating surfaces are explicit.
        z=3.65
        k.rod('Return_inlet',(x+side*.40,y,z),(x+side*.71,y,z),.205,'steel',12)
        k.rod('Return_flange',(x+side*.53,y,z),(x+side*.63,y,z),.25,'frame',12)
        pts=[(x+side*.56,y,z),(x+side*.76,y,z),(x+side*.85,y,z-.035),
             (x+side*.91,y,z-.11),(x+side*.93,y,z-.21),
             (x+side*.93,y,2.17),(x+side*.90,y,2.04),(x+side*.82,y,1.93),
             (x+side*.74,y,1.84),(x+side*.74,y,1.66)]
        curved_pipe('Return_pipe_connected',pts,.115,10)
        k.rod('Deck_coupling',(x+side*.74,y,1.72),(x+side*.74,y,1.93),.18,'steel',12)
        k.box('Return_bracket',(x+side*.68,y,2.60),(.41,.15,.12),'frame',.015)
        k.rod('Return_clamp',(x+side*.93,y,2.53),(x+side*.93,y,2.68),.143,'steel',10)
    k.box('Manifold',(0,-.93,1.91),(1.82,.55,.22),'dark',.045)
    k.box('Manifold_cover',(0,-.93,2.065),(.67,.39,.13),'steel',.025)
    for x in (-.64,.64):
        curved_pipe('Reactor_feed',[(x,-.21,2.02),(x,-.45,2.09),(x,-.60,2.09),(x,-.76,2.02),(x,-.94,2.02)],.09,8)
        k.rod('Feed_coupling',(x,-.68,2.06),(x,-.79,2.02),.125,'frame',10)
    # An external coolant loop ends inside two front sockets, rather than dangling.
    curved_pipe('Front_coolant',[(1.09,-1.24,1.33),(1.09,-1.53,1.33),(1.12,-1.65,1.24),
                               (1.14,-1.65,.72),(1.12,-1.54,.60),(1.09,-1.26,.60)],.095,8)
    for z in (.60,1.33): k.rod('Front_socket',(1.09,-1.29,z),(1.09,-1.48,z),.15,'steel',10)

    # Tiny edge bevels disappear at gameplay scale; reserve topology for silhouettes.
    for obj in k.COLLECTION.objects:
        spans=[max(v.co[i] for v in obj.data.vertices)-min(v.co[i] for v in obj.data.vertices) for i in range(3)]
        if min(spans) < .151:
            for mod in list(obj.modifiers): obj.modifiers.remove(mod)
