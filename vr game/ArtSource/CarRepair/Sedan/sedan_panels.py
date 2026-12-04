"""Fair the front sheet metal in metres and carry its shading across the operable bonnet."""
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree
from mathutils.geometry import barycentric_transform


def prepare_front_surface(mesh):
    mesh.calc_loop_triangles()
    xyz = np.array([v.co[:] for v in mesh.vertices])
    faces = np.array([f.vertices[:] for f in mesh.loop_triangles], dtype=np.int32)
    # Imported UV islands duplicate vertices. Treat their coincident positions
    # as neighbours without merging UVs or changing the removable components.
    _, first, groups = np.unique(np.round(xyz, 5), axis=0, return_index=True, return_inverse=True)
    points = xyz[first].copy()
    tri = groups[faces]
    edges = np.concatenate([tri[:, [0,1]], tri[:, [1,2]], tri[:, [2,0]]])
    edges = np.unique(np.sort(edges, axis=1), axis=0)
    left, right = np.concatenate([edges, edges[:, ::-1]]).T
    def normals(vertices):
        a,b,c = vertices[tri].transpose(1,0,2)
        cross = np.cross(b-a,c-a)
        total = np.zeros_like(vertices)
        for column in tri.T:
            np.add.at(total,column,cross)
        return total / np.maximum(np.linalg.norm(total,axis=1)[:,None],1e-12)
    normal = normals(points)
    x,y,z = points.T
    bonnet = (z > .72) & (normal[:,2] > .29) & (y < -.84)
    wing = (abs(x) > .68) & (z > .37) & (z < .99) & (y < -.80)
    bumper = (y < -1.74) & (abs(x) > .47) & (z < .71)
    apron = (y < -1.96) & (z < .27)
    panel = (bonnet | wing | bumper | apron) & (z > .13)
    doors = (abs(x) > .68) & (y > -1.03) & (y < 1.24) & (z > .23) & (z < 1.05)
    # Keep the tyre and its rim precisely seated.
    tyre = (np.square((y+1.41)/.33) + np.square((z-.35)/.36) < 1.02) & (abs(x)>.58)
    panel &= ~tyre
    # Similar surface directions contribute to the fairing. A lamp opening,
    # arch lip, or folded bumper edge should keep its profile.
    affinity = np.clip((np.sum(normal[left]*normal[right],axis=1)-.45)/.55,0,1)**2
    weight = affinity / np.maximum(np.linalg.norm(points[left]-points[right],axis=1),.005)
    sums = np.maximum(np.bincount(left,weights=weight,minlength=len(points)),1e-10)
    base = points.copy()
    for _ in range(4):
        mean = np.column_stack([np.bincount(left,weights=weight*points[right,k],
                                      minlength=len(points))/sums for k in range(3)])
        step = np.clip(np.sum((mean-points)*normal,axis=1),-.0015,.0015)
        delta = np.clip(np.sum((points-base)*normal,axis=1)+step*.6,-.003,.003)
        points[panel] = (base+normal*delta[:,None])[panel]
    # Ease the bonnet's shallow centre crease into a continuous transverse
    # crown. The compact footprint leaves its front and hinge edges in place.
    across = np.clip(1 - (x / .48)**2, 0, 1)**2
    along = np.clip(1 - ((y + 1.44) / .48)**2, 0, 1)**2
    points[bonnet,2] += (.0055 * across * along)[bonnet]
    mesh.vertices.foreach_set("co",(xyz + (points-base)[groups]).astype(np.float32).ravel())
    mesh.update()
    # Build one continuous shading reference before cutting off the bonnet.
    # Interpolation on this surface also covers new vertices along the cut.
    smooth = normals(points)
    for _ in range(3):
        mean = np.column_stack([np.bincount(left,weights=weight*smooth[right,k],
                                      minlength=len(points))/sums for k in range(3)])
        shaded = panel | doors
        smooth[shaded] = (smooth*.44+mean*.56)[shaded]
        smooth /= np.maximum(np.linalg.norm(smooth,axis=1)[:,None],1e-12)
    selected = tri[(y[tri].min(axis=1) < -.69) | doors[tri].any(axis=1)]
    coords = [Vector(p) for p in points]
    tree = BVHTree.FromPolygons(coords,selected.tolist(),all_triangles=True)
    return tree,coords,[Vector(n) for n in smooth],selected


def apply_front_normals(obj, origin, reference):
    tree,coords,smooth,tri = reference
    mesh = obj.data
    # Preserve the automatic shading of the other parts; normals carried over
    # from the input GLB predate its change of coordinate system.
    for face in mesh.polygons:
        face.use_smooth = True
    mesh.set_sharp_from_angle(angle=np.deg2rad(68))
    mesh.normals_split_custom_set([(0,0,0)]*len(mesh.loops))
    default = [n.vector.copy() for n in mesh.corner_normals]
    result = [(0,0,0)]*len(mesh.loops)
    lookup = {}
    for face in mesh.polygons:
        p = face.center + origin
        door = abs(p.x) > .68 and -1.03 < p.y < 1.24 and .23 < p.z < 1.05
        if face.material_index or (p.y > -.70 and not door) or p.z < .1:
            continue
        hits=[]
        for i in face.vertices:
            if i not in lookup:
                p = mesh.vertices[i].co+origin
                hit,normal,index,_ = tree.find_nearest(p,.0015)
                if index is not None:
                    a,b,c=tri[index]
                    n=barycentric_transform(hit,coords[a],coords[b],coords[c],
                                            smooth[a],smooth[b],smooth[c])
                    lookup[i]=n.normalized() if n.length_squared>.5 else None
                else:
                    lookup[i]=None
            hits.append(lookup[i])
        for corner,n in zip(face.loop_indices,hits):
            if n is None:
                continue
            # Fade through folds rather than switching an entire triangle between
            # normal fields at lamp recesses and the edge of the grille.
            alignment = np.clip((face.normal.dot(n)-.04)/.38,0,1)
            result[corner] = tuple(default[corner].lerp(n,alignment).normalized())
    mesh.normals_split_custom_set(result)
    mesh.update()

def add_hood_return(mesh):
    """Build the inner skin below the shut line without moving the outer surface."""
    import bmesh
    bm = bmesh.new()
    bm.from_mesh(mesh)
    skin = list(bm.faces)
    boundary = [e.link_loops[0] for e in bm.edges if e.is_boundary]
    inner = {v: bm.verts.new((v.co.x,v.co.y,v.co.z-.009)) for v in list(bm.verts)}
    uv = bm.loops.layers.uv.active
    for face in skin:
        outside = list(reversed(list(face.loops)))
        inside = bm.faces.new([inner[loop.vert] for loop in outside])
        inside.smooth = True
        for target,source in zip(inside.loops,outside):
            target[uv].uv = source[uv].uv
    for a in boundary:
        b = a.link_loop_next
        rim = bm.faces.new((b.vert,a.vert,inner[a.vert],inner[b.vert]))
        for target,source in zip(rim.loops,(b,a,a,b)):
            target[uv].uv = source[uv].uv
    bm.normal_update()
    bm.to_mesh(mesh)
    bm.free()
