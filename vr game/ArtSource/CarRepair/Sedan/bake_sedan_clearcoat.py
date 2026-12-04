"""Bake a seamless tangent-space clearcoat micro-normal at 4096 × 4096."""
from pathlib import Path
import struct
import zlib
import numpy as np

def interpolated_noise(size, frequency, rng):
    lattice = rng.standard_normal((frequency,frequency),dtype=np.float32)
    coord = np.arange(size,dtype=np.float32)*frequency/size
    index = coord.astype(int)
    t = coord-index
    t = (t*t*(3-2*t)).astype(np.float32)
    rows = lattice[:,index]*(1-t) + lattice[:,(index+1)%frequency]*t
    return rows[index,:]*(1-t[:,None]) + rows[(index+1)%frequency,:]*t[:,None]

def chunk(tag,data):
    return struct.pack(">I",len(data))+tag+data+struct.pack(">I",zlib.crc32(tag+data))

def bake(path):
    size=4096
    rng=np.random.default_rng(4733)
    height=interpolated_noise(size,490,rng)+.25*interpolated_noise(size,880,rng)
    slope=[(np.roll(height,1,axis=i)-np.roll(height,-1,axis=i))*.13 for i in (1,0)]
    normal=np.stack([*slope,np.ones_like(height)],axis=-1)
    normal/=np.linalg.norm(normal,axis=2,keepdims=True)
    pixels=np.uint8(np.round((normal*.5+.5)*255))
    # PNG Sub filter keeps the little surface variations compact.
    pixels[:,1:]=pixels[:,1:]-pixels[:,:-1]
    data=b"".join(b"\x01"+row.tobytes() for row in pixels)
    path.write_bytes(b"\x89PNG\r\n\x1a\n"+chunk(b"IHDR",struct.pack(">2I5B",size,size,8,2,0,0,0))+chunk(b"IDAT",zlib.compress(data,6))+chunk(b"IEND",b""))

if __name__=="__main__":
    bake(Path(__file__).resolve().parents[3]/"Assets/CarRepair/Textures/Sedan/SedanV2_Clearcoat.png")
