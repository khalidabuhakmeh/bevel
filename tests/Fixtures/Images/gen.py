# Generates synthetic fixtures (original work, CC0). Run once; outputs are committed.
import numpy as np
from PIL import Image, ImageCms
def art(w,h,seed=1):
    y,x=np.mgrid[0:h,0:w]
    r=(x*255/w); g=(y*255/h); b=((x//16+y//16)%2)*90+60
    a=np.stack([r,g,b],-1).astype(np.uint8)
    # asymmetric marker so orientation is visible
    a[:h//5,:w//5]=[255,0,0]
    return Image.fromarray(a)
im=art(640,480)
im.save('baseline.jpg',quality=85)
im.save('progressive.jpg',quality=85,progressive=True)
im.convert('CMYK').save('cmyk.jpg',quality=85)
p3=ImageCms.createProfile('sRGB'); icc=ImageCms.ImageCmsProfile(p3).tobytes()
im.save('icc-profile.jpg',quality=85,icc_profile=icc)
for o in (6,8):
    ex=Image.Exif(); ex[0x0112]=o
    im.save(f'exif-orientation-{o}.jpg',quality=85,exif=ex)
im.save('rgb8.png')
a16=(np.array(im.convert('RGB')).astype(np.uint16)*257)
import struct,zlib
def png16(path,arr):
    h,w,_=arr.shape
    raw=b''.join(b'\x00'+arr[i].astype('>u2').tobytes() for i in range(h))
    def ch(t,d): c=struct.pack('>I',len(d))+t+d; return c+struct.pack('>I',zlib.crc32(t+d))
    open(path,'wb').write(b'\x89PNG\r\n\x1a\n'+ch(b'IHDR',struct.pack('>IIBBBBB',w,h,16,2,0,0,0))+ch(b'IDAT',zlib.compress(raw,9))+ch(b'IEND',b''))
png16('rgb16.png',a16)
im.quantize(64).save('palette.png')
al=im.convert('RGBA'); n=np.array(al); n[...,3]=np.clip(np.mgrid[0:480,0:640][1]*255//640,0,255); Image.fromarray(n).save('alpha.png')
big=art(6000,4000); big.save('large-24mp.jpg',quality=40,subsampling=2)
